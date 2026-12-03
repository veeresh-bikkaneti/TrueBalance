using System.Text.Json;
using Application.Papers;
using Domain.Enums;
using Infrastructure.Data;
using Infrastructure.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TrueBalance.Tests.Sqlite;

namespace TrueBalance.Tests.Papers.Templates;

/// <summary>
/// The paper-templates migration on both stores: every CsvMappingProfiles row
/// becomes a statement PaperTemplate, then the old table is dropped.
/// </summary>
public sealed class PaperTemplatesMigrationTests : SqliteStoreTestBase
{
    private const string SqliteInitialCreate = "20261202172330_InitialCreate";
    private const string SqlitePaperTemplates = "20261203023147_PaperTemplates";
    private const string PostgresVendors = "20261202140407_Vendors";
    private const string PostgresPaperTemplates = "20261203023143_PaperTemplates";

    [Fact]
    public async Task On_sqlite_a_profile_row_becomes_a_statement_template_and_the_old_table_is_dropped()
    {
        var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=" + Path.Combine(Root, "papers-migration.db"))
            .Options;
        using var db = new SqliteOfflineCPADbContext(options);
        var migrator = db.GetService<IMigrator>();

        // Stop before the paper-templates migration and leave one fake profile row.
        await migrator.MigrateAsync(SqliteInitialCreate);
        var profileId = Guid.NewGuid();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO \"CsvMappingProfiles\" " +
            "(\"Id\",\"BankName\",\"DateColumn\",\"DescriptionColumn\",\"AmountColumn\",\"BalanceColumn\"," +
            "\"DateFormat\",\"AmountLayout\",\"DebitsCarryMinus\",\"IndicatorColumn\",\"MoneyInMarker\",\"MoneyOutMarker\",\"BalanceMeaning\",\"LayoutConfirmed\") " +
            $"VALUES ('{profileId}','Fake Bank 1','Date','Memo','Amt','Bal','yyyy-MM-dd',0,1,'DrCr','in','out',1,1)");

        await migrator.MigrateAsync();

        var template = await db.PaperTemplates.SingleAsync();
        Assert.Equal(profileId, template.Id);
        Assert.Equal("Fake Bank 1", template.Name);
        Assert.Equal("statement", template.KindId);
        Assert.Equal(PaperFormat.Csv, template.Format);
        Assert.Null(template.LayoutFingerprint);
        Assert.True(template.LayoutConfirmed);
        Assert.Equal(0, template.TimesUsed);
        Assert.Null(template.LastUsedUtc);

        using var map = JsonDocument.Parse(template.FieldMapJson);
        Assert.Equal("Date", map.RootElement.GetProperty("date").GetProperty("header").GetString());
        Assert.Equal("Memo", map.RootElement.GetProperty("description").GetProperty("header").GetString());
        Assert.Equal("Amt", map.RootElement.GetProperty("amount").GetProperty("header").GetString());
        Assert.Equal("Bal", map.RootElement.GetProperty("balance").GetProperty("header").GetString());
        Assert.Equal(JsonValueKind.Null, map.RootElement.GetProperty("debit").ValueKind);
        Assert.Equal(JsonValueKind.Null, map.RootElement.GetProperty("credit").ValueKind);

        using var opts = JsonDocument.Parse(template.OptionsJson);
        Assert.Equal("yyyy-MM-dd", opts.RootElement.GetProperty("dateStyle").GetString());
        Assert.Equal("Signed", opts.RootElement.GetProperty("amountLayout").GetString());
        Assert.True(opts.RootElement.GetProperty("debitsCarryMinus").GetBoolean());
        Assert.Equal("DrCr", opts.RootElement.GetProperty("indicatorColumn").GetString());
        Assert.Equal("in", opts.RootElement.GetProperty("moneyInMarker").GetString());
        Assert.Equal("out", opts.RootElement.GetProperty("moneyOutMarker").GetString());
        Assert.Equal("Available", opts.RootElement.GetProperty("balanceMeaning").GetString());

        // The same JSON the app parses back into the old profile shape.
        var profile = CsvProfileTemplates.ToProfile(template);
        Assert.Equal("Fake Bank 1", profile.BankName);
        Assert.Equal("Date", profile.DateColumn);
        Assert.Equal("Memo", profile.DescriptionColumn);
        Assert.Equal("Amt", profile.AmountColumn);
        Assert.Equal("Bal", profile.BalanceColumn);
        Assert.Equal("yyyy-MM-dd", profile.DateFormat);
        Assert.Equal(AmountLayout.Signed, profile.AmountLayout);
        Assert.True(profile.DebitsCarryMinus);
        Assert.Equal("DrCr", profile.IndicatorColumn);
        Assert.Equal("in", profile.MoneyInMarker);
        Assert.Equal("out", profile.MoneyOutMarker);
        Assert.Equal(BalanceMeaning.Available, profile.BalanceMeaning);
        Assert.True(profile.LayoutConfirmed);

        // The old table is gone.
        var oldTables = await db.Database
            .SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CsvMappingProfiles'")
            .ToListAsync();
        Assert.Empty(oldTables);
    }

    [Fact]
    public void On_postgres_the_migration_script_copies_profiles_then_drops_the_old_table()
    {
        // Script generation only: no server is contacted.
        var options = new DbContextOptionsBuilder<OfflineCPADbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused;Password=unused")
            .Options;
        using var db = new OfflineCPADbContext(options);
        var script = db.GetService<IMigrator>().GenerateScript(PostgresVendors, PostgresPaperTemplates);

        var insert = script.IndexOf("INSERT INTO \"PaperTemplates\"", StringComparison.Ordinal);
        var from = script.IndexOf("FROM \"CsvMappingProfiles\"", StringComparison.Ordinal);
        var drop = script.IndexOf("DROP TABLE \"CsvMappingProfiles\"", StringComparison.Ordinal);
        Assert.True(insert >= 0, "script has no profile copy into PaperTemplates");
        Assert.True(from > insert, "script copies from the old table");
        Assert.True(drop > from, "the old table is dropped after the copy");
        Assert.Contains("'statement'", script);
        Assert.Contains("jsonb_build_object", script);
    }
}
