using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TrueBalance.Desktop;

/// <summary>
/// The one window of the app: a locked-down view of the local server's own pages.
/// It is not a browser: everything outside the app's origin is refused.
/// </summary>
public sealed class MainForm : Form
{
    private const double MinZoom = 0.8; // 80 percent
    private const double MaxZoom = 1.5; // 150 percent

    // ShowWindow: show the window in the size and state it already has. SW_RESTORE is not
    // used on purpose, because it would shrink a maximized window.
    private const int SwShow = 5;

    private readonly NavigationGuard _guard;
    private readonly Uri _home;
    private readonly string _startRoute;
    private readonly string _userDataFolder;
    private readonly WebView2 _view = new();
    private readonly Label _splash = new();
    private bool _pageShown;

    public MainForm(int port, string userDataFolder, string startRoute = "/")
    {
        _guard = new NavigationGuard(port);
        _home = new Uri($"http://127.0.0.1:{port}/");
        // The shell routes after '#', so step 2's route is '/#/vault'.
        _startRoute = startRoute.StartsWith('#') ? startRoute : "/" + startRoute.TrimStart('/');
        _userDataFolder = userDataFolder;

        Text = "TrueBalance";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(720, 480);
        Size = new Size(1024, 720);
        LoadIcon();

        // A plain splash until the page has loaded.
        _splash.Text = "Opening your books…";
        _splash.Dock = DockStyle.Fill;
        _splash.TextAlign = ContentAlignment.MiddleCenter;
        _splash.Font = new Font("Segoe UI", 14F, FontStyle.Regular, GraphicsUnit.Point);
        Controls.Add(_splash);

        Shown += async (_, _) => await OpenBooksAsync();
    }

    /// <summary>
    /// Starts listening so a second start can bring this window forward. The handle belongs
    /// to the caller; this window only waits on it.
    /// </summary>
    public void AttachBringToFront(EventWaitHandle bringToFront, EventWaitHandle cameForward)
    {
        // The listener starts before the window is shown, and BeginInvoke needs a handle,
        // so the handle is made now rather than on the first signal.
        _ = Handle;

        var listener = new Thread(() =>
        {
            try
            {
                while (bringToFront.WaitOne())
                {
                    try
                    {
                        // The second start waits on this, so it can keep its right to hand
                        // the foreground over until the window is actually up.
                        BeginInvoke((MethodInvoker)(() =>
                        {
                            ComeForward();
                            cameForward.Set();
                        }));
                    }
                    catch (ObjectDisposedException)
                    {
                        return; // the window is gone
                    }
                    catch (InvalidOperationException)
                    {
                        return; // the window is closing
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                return; // the handle went away with the app
            }
        });
        listener.IsBackground = true;
        listener.Start();
    }

    /// <summary>Restores and raises the window, the way a click on its taskbar button does.</summary>
    internal void ComeForward()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Show();
        ShowWindow(Handle, SwShow);
        BringToFront();
        Activate();

        // Activate works inside this process only; Windows needs the explicit call to lift
        // the window over whatever app the person is looking at.
        SetForegroundWindow(Handle);
    }

    // DllImport, not LibraryImport: this project does not compile unsafe code.
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    private void LoadIcon()
    {
        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("TrueBalance.App.ico");
            if (stream is not null)
            {
                Icon = new Icon(stream);
            }
        }
        catch (ArgumentException)
        {
            // Fall back to the default icon rather than failing to open.
        }
    }

    private async Task OpenBooksAsync()
    {
        try
        {
            // The browser's own files (cache, cookies) live under the app's data folder.
            var environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: _userDataFolder,
                options: null);

            _view.Dock = DockStyle.Fill;
            _view.CoreWebView2InitializationCompleted += ViewReady;
            _view.NavigationStarting += NavigationStarting;
            _view.NavigationCompleted += FirstPageShown;
            _view.ZoomFactorChanged += KeepZoomInRange;
            Controls.Add(_view);
            _view.BringToFront();

            await _view.EnsureCoreWebView2Async(environment);
            _view.CoreWebView2.Navigate(new Uri(_home, _startRoute).AbsoluteUri);
        }
        catch (Exception ex)
        {
            AppLog.Error($"The window could not open: {ex.Message}");
            MessageBox.Show(
                this,
                "TrueBalance could not open its window. Please start it again from its shortcut.",
                "TrueBalance",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            Close();
        }
    }

    private void ViewReady(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess || _view.CoreWebView2 is null)
        {
            return;
        }

        var core = _view.CoreWebView2;
        var settings = core.Settings;

        core.NewWindowRequested += NewWindowRequested; // new-window requests are cancelled

        // Each assignment is a setting Microsoft documents as one the host can turn off.
        // https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/winrt/microsoft_web_webview2_core/corewebview2settings
        // IsReputationCheckingRequired false disables SmartScreen for WebViews that share this user data folder.
        // Windows can still override that with its own SmartScreen setting; this does not turn off runtime updates.
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.IsZoomControlEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsReputationCheckingRequired = false;
        settings.IsWebMessageEnabled = true;

        // BG-139 / BG-149: without a DownloadStarting handler the runtime's save UI never
        // appears in this window and a download (the CPA packet, report CSV/XLSX) silently
        // goes nowhere. Hold a deferral across the modal dialog, let the runtime write the
        // file, verify it exists on disk, and post the real path back to the page.
        core.DownloadStarting += DownloadStarting;

        // BG-149: exports are written to disk by the backend now, so the page asks the
        // host to open the containing folder instead of downloading a blob.
        core.WebMessageReceived += WebMessageReceived;
    }

    private void DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var deferral = e.GetDeferral();
        var webView = sender as CoreWebView2 ?? _view.CoreWebView2;
        var notified = false;
        CoreWebView2DownloadOperation? operation = null;
        string? targetPath = null;

        void NotifyOnce()
        {
            if (notified || operation is null)
            {
                return;
            }

            if (operation.State == CoreWebView2DownloadState.InProgress)
            {
                return;
            }

            notified = true;
            operation.StateChanged -= OnStateChanged;

            var actualPath = string.IsNullOrWhiteSpace(operation.ResultFilePath)
                ? targetPath
                : operation.ResultFilePath;
            var isCompleted = operation.State == CoreWebView2DownloadState.Completed;
            PostDownloadResult(webView, DownloadSaveOutcome.VerifySavedFileJson(actualPath, isCompleted));
        }

        void OnStateChanged(object? _, object __) => NotifyOnce();

        try
        {
            using var dialog = new SaveFileDialog
            {
                FileName = DownloadSaveOutcome.ResolveInitialFileName(e.ResultFilePath),
                Filter = "All files (*.*)|*.*",
            };
            if (!string.IsNullOrWhiteSpace(e.ResultFilePath))
            {
                var initialDirectory = Path.GetDirectoryName(e.ResultFilePath);
                if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                {
                    dialog.InitialDirectory = initialDirectory;
                }
            }

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                e.ResultFilePath = dialog.FileName;
                e.Handled = true;
                targetPath = e.ResultFilePath;

                operation = e.DownloadOperation;
                if (operation is null)
                {
                    PostDownloadResult(webView, DownloadSaveOutcome.FailedJson());
                    return;
                }

                operation.StateChanged += OnStateChanged;
            }
            else
            {
                e.Cancel = true;
                PostDownloadResult(webView, DownloadSaveOutcome.CancelledJson());
            }
        }
        finally
        {
            deferral.Complete();
        }

        // In case the operation reached a terminal state before the handler could observe it.
        NotifyOnce();
    }

    private void PostDownloadResult(CoreWebView2? webView, string json)
    {
        if (IsDisposed || webView is null)
        {
            return;
        }

        try
        {
            webView.PostWebMessageAsJson(json);
        }
        catch (ObjectDisposedException)
        {
            // The window closed before the download outcome could be posted.
        }
        catch (InvalidOperationException)
        {
            // The WebView2 core is no longer available.
        }
    }

    /// <summary>
    /// Listens for page messages. Today only { type: 'tb-open-folder', path }: the page
    /// has just been told where an export was saved and the owner asked to see the folder,
    /// so Explorer opens with the file itself selected.
    /// </summary>
    private void WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }
            if (!root.TryGetProperty("type", out var type) || type.GetString() != "tb-open-folder")
            {
                return;
            }
            if (!root.TryGetProperty("path", out var pathElement))
            {
                return;
            }
            var path = pathElement.GetString();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }
            if (!File.Exists(path))
            {
                AppLog.Error($"The export folder was not opened; the file is gone: {path}");
                return;
            }
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            AppLog.Error($"The export folder could not be opened: {ex.Message}");
        }
    }

    private void NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        // The control hands the address over as text; a malformed one is simply cancelled.
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var target)
            || _guard.Decide(target) == NavigationDecision.Cancel)
        {
            e.Cancel = true; // links marked external are not opened at all in this slice
        }
    }

    private void NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true; // new-window requests are cancelled
    }

    private void KeepZoomInRange(object? sender, EventArgs e)
    {
        if (_view.ZoomFactor is < MinZoom or > MaxZoom)
        {
            _view.ZoomFactor = Math.Clamp(_view.ZoomFactor, MinZoom, MaxZoom);
        }
    }

    private void FirstPageShown(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_pageShown)
        {
            return;
        }

        _pageShown = true;
        _splash.Visible = false;

        if (!e.IsSuccess)
        {
            AppLog.Error($"The first page did not open ({e.WebErrorStatus}).");
            MessageBox.Show(
                this,
                "TrueBalance opened, but its books did not come up on this PC.",
                "TrueBalance",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            Close();
        }
    }
}
