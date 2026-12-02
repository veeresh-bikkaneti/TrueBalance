using Backend.Hosting;

// The console front door. The Windows app (OfflineCPA/src/Desktop) calls the
// same BackendHost.Build with HostMode.Desktop and a per-user data folder.
BackendHost.Build(args, HostMode.Server, dataFolder: null).Run();
