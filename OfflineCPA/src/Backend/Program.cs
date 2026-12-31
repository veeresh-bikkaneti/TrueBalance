using Backend.Hosting;

// The console front door. The Windows app (OfflineCPA/src/Desktop) calls the
// same BackendHost.Build with HostMode.Desktop and a per-user data folder.
//
// --data-folder <full path> (or TRUEBALANCE_DATA_FOLDER) moves the books, logs,
// content and screens under that folder. The mode stays Server.
string? dataFolder;
try
{
    dataFolder = DesktopData.ResolveOverride(args, Environment.GetEnvironmentVariable(DesktopData.FolderEnvironmentVariable));
}
catch (DataFolderException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

if (dataFolder is not null)
{
    // The seed charts, tax maps and screens are read from the folder, so they are copied there
    // before the host is built. The screens folder is handed to the host through its webroot variable.
    DesktopData.CopyShippedFiles(AppContext.BaseDirectory, dataFolder);
    Infrastructure.Services.ContentFolder.Root = DesktopData.ContentPath(dataFolder);
    Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", DesktopData.ScreensPath(dataFolder));
}

BackendHost.Build(args, HostMode.Server, dataFolder).Run();
return 0;
