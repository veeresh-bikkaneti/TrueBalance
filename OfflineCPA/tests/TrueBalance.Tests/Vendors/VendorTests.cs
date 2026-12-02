using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Data.Sqlite;
using Application.Interfaces;
using Application.Uploads;
using Application.Vendors;
using Backend.Endpoints;
using Infrastructure.Data;
using Infrastructure.Options;
using Infrastructure.Vault;
using Infrastructure.Vendors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrueBalance.Tests.Pii;
using TrueBalance.Tests.Pii.Fixtures;

namespace TrueBalance.Tests.Vendors;

public sealed class VendorTests : IDisposable
{
    // Synthetic EIN shapes. They are not issued to anyone; the masker only checks the shape.
    private const string OtherEin = "98-7654321";
    private const string LockedEin = "11-1111111";

    private readonly string _root = Directory.CreateTempSubdirectory("tb-vendors-").FullName;
    private string DbPath => Path.Combine(_root, "books.db");
    private string Uploads => Path.Combine(_root, "uploads");

    public void Dispose()
    {
        using var pooled = new SqliteConnection($"Data Source={DbPath}");
        SqliteConnection.ClearPool(pooled);
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task The_vendors_migration_runs_on_sqlite_and_the_row_keeps_only_the_last_four()
    {
        await using var db = await MigratedSqliteAsync();
        var vault = await OpenVaultAsync();
        var useCases = new VendorUseCases(new EfVendorStore(db), new MaskingPiiMasker(), vault);

        var saved = await useCases.AddAsync("Pat Example", true, "ssn", FakePii.SsnFormatted);
        Assert.Equal("6789", saved.TaxIdLastFour);
        Assert.Equal("ssn", saved.TaxIdType);
        Assert.Equal("Pat Example", saved.Name);

        var duplicate = await Assert.ThrowsAsync<VendorDuplicateException>(() =>
            useCases.AddAsync("Other Example", false, "ssn", FakePii.SsnBare));
        Assert.Equal("Pat Example", duplicate.ExistingName);
        Assert.Equal(1, await CountAsync(db));

        var named = await useCases.AddAsync(FakePii.SsnFormatted, false, "ein", OtherEin);
        Assert.DoesNotContain(FakePii.SsnBare, named.Name, StringComparison.Ordinal);
        Assert.DoesNotContain(FakePii.SsnFormatted, named.Name, StringComparison.Ordinal);

        await AssertNoFullTaxIdAsync(db);

        var other = Guid.NewGuid();
        var stored = await ReadSecretAsync(db, saved.Id);
        Assert.Throws<VaultException>(() => vault.Open(other, stored));
        Assert.Equal(FakePii.SsnBare, Encoding.UTF8.GetString(vault.Open(saved.Id, stored)));

        vault.Lock();
        await Assert.ThrowsAsync<VaultLockedException>(() =>
            useCases.AddAsync("Locked Example", true, "ein", LockedEin));
        Assert.Equal(2, await CountAsync(db));
    }

    [Fact]
    public async Task No_route_response_or_log_line_contains_the_full_tax_id_and_a_bad_one_is_refused()
    {
        await using (var ready = await MigratedSqliteAsync())
        {
            _ = ready;
        }

        var vault = await OpenVaultAsync();
        var log = new Vault.VaultPassphraseTests.CapturingLog();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(log).AddFilter<Vault.VaultPassphraseTests.CapturingLog>(null, LogLevel.Trace);
        builder.Services.AddDbContext<OfflineCPADbContext>(o => o.UseSqlite($"Data Source={DbPath}"));
        builder.Services.AddSingleton<IPiiMasker>(new MaskingPiiMasker());
        builder.Services.AddSingleton<ISecretCipher>(vault);
        builder.Services.AddScoped<IVendorStore, EfVendorStore>();
        new VendorEndpoints().AddServices(builder.Services);
        await using var app = builder.Build();
        new VendorEndpoints().Map(app);
        await app.StartAsync();
        var client = app.GetTestClient();

        var bad = await client.PostAsJsonAsync("/api/vendors", new { name = "Pat Example", issue1099 = true, taxIdType = "ssn", taxId = "000-00-0000" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("not a valid SSN", await bad.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var added = await client.PostAsJsonAsync("/api/vendors", new { name = "Pat Example", issue1099 = true, taxIdType = "ssn", taxId = FakePii.SsnFormatted });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var body = await added.Content.ReadAsStringAsync();
        Assert.DoesNotContain(FakePii.SsnBare, body, StringComparison.Ordinal);
        Assert.DoesNotContain(FakePii.SsnFormatted, body, StringComparison.Ordinal);
        Assert.Contains("6789", body, StringComparison.Ordinal);

        var again = await client.PostAsJsonAsync("/api/vendors", new { name = "Other Example", issue1099 = false, taxIdType = "ssn", taxId = FakePii.SsnFormatted });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Contains("Pat Example", await again.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var list = await client.GetStringAsync("/api/vendors");
        Assert.DoesNotContain(FakePii.SsnBare, list, StringComparison.Ordinal);
        Assert.DoesNotContain(FakePii.EinFormatted, list, StringComparison.Ordinal);

        Assert.NotEmpty(log.Lines);
        Assert.All(log.Lines, line =>
        {
            Assert.DoesNotContain(FakePii.SsnBare, line, StringComparison.Ordinal);
            Assert.DoesNotContain(FakePii.SsnFormatted, line, StringComparison.Ordinal);
            Assert.DoesNotContain(FakePii.EinFormatted, line, StringComparison.Ordinal);
        });
    }

    private async Task<OfflineCPADbContext> MigratedSqliteAsync()
    {
        var options = new DbContextOptionsBuilder<OfflineCPADbContext>().UseSqlite($"Data Source={DbPath}").Options;
        var db = new OfflineCPADbContext(options);
        var migrations = db.Database.GetMigrations().ToList();
        Assert.Contains("Vendors", migrations[^1], StringComparison.Ordinal);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                "ProductVersion" TEXT NOT NULL
            );
            """);
        foreach (var id in migrations.Take(migrations.Count - 1))
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ({id}, {"8.0.10"})""");
        }

        await db.Database.MigrateAsync();
        return db;
    }

    private async Task<EncryptedFileVault> OpenVaultAsync()
    {
        var vault = new EncryptedFileVault(Microsoft.Extensions.Options.Options.Create(new UploadOptions { Directory = Uploads }));
        await vault.SetupAsync("twelve chars!");
        return vault;
    }

    private static async Task<int> CountAsync(OfflineCPADbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """SELECT COUNT(*) FROM "Vendors";""";
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task AssertNoFullTaxIdAsync(OfflineCPADbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """SELECT "Name", "TaxIdKind", "TaxIdLastFour", "TaxIdFingerprint", "EncryptedTaxId" FROM "Vendors";""";
        await using var reader = await command.ExecuteReaderAsync();
        var seen = 0;
        while (await reader.ReadAsync())
        {
            seen++;
            for (var i = 0; i < 4; i++)
            {
                var text = reader.IsDBNull(i) ? string.Empty : reader.GetString(i);
                Assert.DoesNotContain(FakePii.SsnBare, text, StringComparison.Ordinal);
                Assert.DoesNotContain(FakePii.SsnFormatted, text, StringComparison.Ordinal);
                Assert.DoesNotContain(OtherEin, text, StringComparison.Ordinal);
                Assert.DoesNotContain("987654321", text, StringComparison.Ordinal);
            }

            var secret = (byte[])reader.GetValue(4);
            var asText = Encoding.Latin1.GetString(secret);
            Assert.DoesNotContain(FakePii.SsnBare, asText, StringComparison.Ordinal);
            Assert.DoesNotContain("987654321", asText, StringComparison.Ordinal);
        }

        Assert.Equal(2, seen);
    }

    private static async Task<byte[]> ReadSecretAsync(OfflineCPADbContext db, Guid id)
    {
        var vendor = await db.Vendors.SingleAsync(v => v.Id == id);
        return vendor.EncryptedTaxId!;
    }
}
