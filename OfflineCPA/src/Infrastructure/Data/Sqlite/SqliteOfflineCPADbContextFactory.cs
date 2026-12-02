using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Infrastructure.Data.Sqlite;

/// <summary>
/// Design-time factory so the SQLite migrations can be generated from the
/// Infrastructure project itself, with no startup project:
/// dotnet ef migrations add InitialCreate --project src/Infrastructure
///   --context SqliteOfflineCPADbContext --output-dir Data/Sqlite/Migrations
/// </summary>
public sealed class SqliteOfflineCPADbContextFactory : global::Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<SqliteOfflineCPADbContext>
{
    public SqliteOfflineCPADbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SqliteOfflineCPADbContext>()
            .UseSqlite("Data Source=books-design-time.db")
            .Options;

        return new SqliteOfflineCPADbContext(options);
    }
}
