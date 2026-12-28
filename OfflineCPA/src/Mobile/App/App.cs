using Android.App;
using Android.Content.PM;
using Android.Runtime;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Hosting;

namespace TrueBalance.Mobile;

public sealed class App : Microsoft.Maui.Controls.Application
{
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState) => new(new MainPage());
}

public sealed class MainPage : ContentPage
{
    public MainPage()
    {
        var folder = Microsoft.Maui.Storage.FileSystem.AppDataDirectory;
        Infrastructure.Services.ContentFolder.Root = Unpack(Path.Combine(folder, "content"));
        var dispatcher = new global::Mobile.Bridge.Dispatcher(Path.Combine(folder, "books"));
        var web = new HybridWebView { HybridRoot = "wwwroot", DefaultFile = "index.html" };
        web.RawMessageReceived += async (_, e) =>
        {
            var message = e.Message ?? string.Empty;
            // Spike only: the test page reports its step results, which hold no user data.
            if (message.StartsWith("log:", StringComparison.Ordinal))
            {
                Android.Util.Log.Info("tbspike", message[4..]);
                return;
            }

            var reply = await Task.Run(() => dispatcher.HandleAsync(message));
            MainThread.BeginInvokeOnMainThread(() => web.SendRawMessage(reply));
        };
        Content = web;
    }

    private static string Unpack(string root)
    {
        var assembly = typeof(MainPage).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("content/", StringComparison.Ordinal)))
        {
            var target = Path.Combine(root, name["content/".Length..].Replace('\\', '/'));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = assembly.GetManifestResourceStream(name)!;
            using var file = File.Create(target);
            source.CopyTo(file);
        }

        return root;
    }
}

[Activity(MainLauncher = true, Theme = "@style/Maui.SplashTheme", ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public sealed class MainActivity : Microsoft.Maui.MauiAppCompatActivity;

[Android.App.Application(AllowBackup = false)]
public sealed class MainApplication(IntPtr handle, JniHandleOwnership ownership) : Microsoft.Maui.MauiApplication(handle, ownership)
{
    protected override Microsoft.Maui.Hosting.MauiApp CreateMauiApp()
    {
        var builder = Microsoft.Maui.Hosting.MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        return builder.Build();
    }
}
