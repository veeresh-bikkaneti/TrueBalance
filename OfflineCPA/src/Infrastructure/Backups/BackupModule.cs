using Application.Backups;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Backups;

/// <summary>Registers every backup adapter. Found by convention like every other Infrastructure folder.</summary>
public sealed class BackupModule : IAdapterModule
{
    public void Register(IServiceCollection services)
    {
        services.AddSingleton<IBackupPaths, BackupPaths>();
        services.AddSingleton<IBackupKeys, BackupKeys>();
        services.AddSingleton<IBackupSnapshot, SqliteBackupSnapshot>();
        services.AddSingleton<IBackupBundleWriter, BackupBundleWriterImpl>();
        services.AddSingleton<IBackupBundleReader, BackupBundleReaderImpl>();
        services.AddSingleton<IBackupIndexStore, BackupIndexStore>();
        services.AddSingleton<IDataFolderSwap, DataFolderSwap>();
        services.AddSingleton<RestoreGate>();
        services.AddSingleton<IFingerprintKeyStore, Infrastructure.Pii.FingerprintKeyStoreAdapter>();
        services.AddScoped<IBooksSummaryStore, EfBooksSummaryStore>();
        services.AddScoped<IBooksHostControl, BooksHostControl>();
    }
}
