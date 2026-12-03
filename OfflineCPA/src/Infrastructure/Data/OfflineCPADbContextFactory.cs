using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Infrastructure.Data;

/// <summary>
/// Design-time factory so the Postgres migrations can be generated from the
/// Infrastructure project itself, with no startup project:
/// dotnet ef migrations add TripsAndExpenses --project src/Infrastructure
///   --context OfflineCPADbContext --output-dir Migrations
/// The connection string is never used; the factory only builds the model.
/// </summary>
public sealed class OfflineCPADbContextFactory : global::Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<OfflineCPADbContext>
{
    public OfflineCPADbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<OfflineCPADbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=design-time-unused;Username=unused;Password=unused")
            .Options;
        return new OfflineCPADbContext(options);
    }
}
