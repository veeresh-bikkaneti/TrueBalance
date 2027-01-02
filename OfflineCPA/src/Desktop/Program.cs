using System.Runtime.InteropServices;
using Backend.Hosting;

namespace TrueBalance.Desktop;

/// <summary>
/// The Windows app: one instance, one window, and the local server inside the same
/// process. Nothing else happens here; the window itself is MainForm.
/// </summary>
internal static class Program
{
    private const int ExitOk = 0;
    private const int ExitFailure = 1;

    [STAThread]
    private static int Main(string[] args)
    {
        // Fully qualified: the solution has a root namespace named Application.
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

        // The self-test path has no window at all.
        if (AppArgs.Parse(args).IsSelfTest)
        {
            return SelfTestRunner.RunAsync().GetAwaiter().GetResult();
        }

        string dataFolder;
        try
        {
            dataFolder = DesktopData.ResolveOverride(args, Environment.GetEnvironmentVariable(DesktopData.FolderEnvironmentVariable))
                ?? DesktopData.DefaultFolder;
        }
        catch (DataFolderException ex)
        {
            MessageBox.Show(ex.Message, "TrueBalance", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return ExitFailure;
        }

        var logFolder = AppFolders.LogsFolder(dataFolder);
        Directory.CreateDirectory(logFolder);
        AppLog.Start(logFolder);
        InstallCrashHandlers();

        using var gate = new SingleInstanceGate();
        if (!gate.TryAcquire())
        {
            // Windows lets a window lift itself over other apps only when the process that
            // asked it to has the right to hand over the foreground. Nobody clicked this
            // copy's window, so grant that right first, then ask the running copy to come
            // forward.
            AllowSetForegroundWindow(AsfwAny);
            gate.SignalExisting();
            return ExitOk;
        }

        // The window is seconds away while the server starts, so the handle a second start
        // signals is opened here, not with the window. A signal that arrives in the meantime
        // stays set until the window listens for it. This process owns the handle.
        using var bringToFront = gate.ListenForBringToFront();
        using var cameForward = gate.ReportCameForward();
        return RunWindow(bringToFront, cameForward, dataFolder, logFolder);
    }

    /// <summary>ASFW_ANY: let whichever process is listening take the foreground.</summary>
    private const int AsfwAny = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static int RunWindow(
        EventWaitHandle bringToFront, EventWaitHandle cameForward, string dataFolder, string logFolder)
    {
        AppHost? host = null;
        try
        {
            try
            {
                host = AppHost.StartAsync(Array.Empty<string>(), dataFolder).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                AppLog.Error($"The local server did not start: {ex.Message}");
                MessageBox.Show(
                    $"TrueBalance could not start its books on this PC.\n\nDetails are in the log folder:\n{logFolder}",
                    "TrueBalance",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return ExitFailure;
            }

            AppLog.Info($"The local server is listening on 127.0.0.1:{host.Port}.");

            // When a vault exists and is locked, the window opens on step 2's route
            // (unlock the books) instead of home.
            var startRoute = host.BooksAreLockedAsync().GetAwaiter().GetResult() ? "/#/vault" : "/";

            var form = new MainForm(host.Port, AppFolders.WebView2Folder(dataFolder), startRoute);
            form.AttachBringToFront(bringToFront, cameForward);
            System.Windows.Forms.Application.Run(form);

            return ExitOk;
        }
        finally
        {
            if (host is not null)
            {
                // Closing the window stops the server and waits for it, up to 10 seconds.
                host.StopAsync().GetAwaiter().GetResult();
                host.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }

            AppLog.Info("TrueBalance closed.");
        }
    }

    private static int _crashShown;

    /// <summary>
    /// UI thread, process exceptions, and unobserved tasks. One dialog, one log line.
    /// The subscriptions themselves are not exercised by a unit test.
    /// </summary>
    private static void InstallCrashHandlers()
    {
        System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, e) => ShowCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowCrash(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ShowCrash(e.Exception);
            e.SetObserved();
        };
    }

    private static void ShowCrash(Exception? exception)
    {
        if (Interlocked.Exchange(ref _crashShown, 1) == 1)
        {
            return;
        }

        CrashReport.Report(
            exception,
            text => MessageBox.Show(text, "TrueBalance", MessageBoxButtons.OK, MessageBoxIcon.Error),
            (message, ex) =>
            {
                if (ex is null)
                {
                    AppLog.Error(message);
                }
                else
                {
                    AppLog.Error(message, ex);
                }
            });
    }
}
