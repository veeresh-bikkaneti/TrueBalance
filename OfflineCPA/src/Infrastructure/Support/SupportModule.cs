using System.Text;
using Application.Backups;
using Application.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Support;

/// <summary>Support files live in a "support" folder under the one data folder.</summary>
public sealed class SupportFileStore(IBackupPaths paths) : ISupportFileStore
{
    public async Task<string> SaveAsync(string fileName, string content, CancellationToken ct = default)
    {
        var folder = Path.Combine(paths.DataFolder, "support");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        await File.WriteAllTextAsync(path, content, Encoding.UTF8, ct);
        return path;
    }
}

public sealed class SupportModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<ErrorJournal>();
        services.AddSingleton<ISupportFileStore, SupportFileStore>();
    }
}
