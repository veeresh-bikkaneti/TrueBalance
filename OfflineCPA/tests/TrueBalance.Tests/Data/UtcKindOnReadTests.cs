using System.Text.Json;
using Domain.Entities;
using Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace TrueBalance.Tests.Data;

/// <summary>
/// BG-390: a *Utc column must come back from SQLite as DateTimeKind.Utc, so the API writes the trailing "Z".
/// Uses the real EF SQLite provider on a shared in-memory connection. Fake data only.
/// </summary>
public class UtcKindOnReadTests
{
    [Fact]
    public async Task A_utc_column_reads_back_as_utc_and_serializes_with_z()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<OfflineCPADbContext>().UseSqlite(connection).Options;
        var at = new DateTime(2027, 1, 1, 5, 30, 0, DateTimeKind.Utc);

        await using (var writer = new OfflineCPADbContext(options))
        {
            await writer.Database.EnsureCreatedAsync();
            writer.BookSettings.Add(new BookSettings { Chart = "sole-proprietor", LastBackupAtUtc = at });
            await writer.SaveChangesAsync();
        }

        await using var reader = new OfflineCPADbContext(options);
        var saved = await reader.BookSettings.AsNoTracking().SingleAsync();

        Assert.Equal(DateTime.SpecifyKind(at, DateTimeKind.Utc), saved.LastBackupAtUtc);
        Assert.Equal(DateTimeKind.Utc, saved.LastBackupAtUtc!.Value.Kind);
        Assert.EndsWith("Z\"", JsonSerializer.Serialize(saved.LastBackupAtUtc));
    }
}
