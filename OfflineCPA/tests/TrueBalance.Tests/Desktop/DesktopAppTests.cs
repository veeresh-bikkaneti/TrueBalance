using TrueBalance.Desktop;
using Xunit;

namespace TrueBalance.Tests.Desktop;

public class NavigationGuardTests
{
    private const int Port = 5173;
    private readonly NavigationGuard _guard = new(Port);

    [Fact]
    public void Allows_the_app_origin()
    {
        Assert.Equal(NavigationDecision.Allow, _guard.Decide(new Uri("http://127.0.0.1:5173/")));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5173/ledger")]
    [InlineData("http://127.0.0.1:5173/api/vault/status?full=1")]
    [InlineData("http://127.0.0.1:5173/index.html")]
    public void Allows_pages_under_the_app_origin(string url)
    {
        Assert.Equal(NavigationDecision.Allow, _guard.Decide(new Uri(url)));
    }

    [Fact]
    public void Cancels_another_port_on_the_same_host()
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(new Uri("http://127.0.0.1:9999/")));
    }

    [Theory]
    [InlineData("http://localhost:5173/")]
    [InlineData("http://example.com/")]
    [InlineData("https://127.0.0.1:5173/")]
    public void Cancels_another_host_or_scheme(string url)
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(new Uri(url)));
    }

    [Fact]
    public void Cancels_file_scheme()
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(new Uri("file:///C:/Users/me/papers/bank.pdf")));
    }

    [Fact]
    public void Cancels_data_scheme()
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(new Uri("data:text/html;base64,SGVsbG8=")));
    }

    [Fact]
    public void Cancels_javascript_scheme()
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(new Uri("javascript:alert(1)")));
    }

    [Fact]
    public void Cancels_a_null_target()
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(null));
    }

    [Fact]
    public void Cancels_a_relative_target()
    {
        Assert.Equal(NavigationDecision.Cancel, _guard.Decide(new Uri("somepage", UriKind.Relative)));
    }
}

public class AppFoldersTests
{
    [Fact]
    public void Data_folder_lives_under_the_local_app_data_base()
    {
        var data = AppFolders.DataFolder(Path.Combine("C:", "Users", "me", "AppData", "Local"));
        Assert.Equal("TrueBalance", Path.GetFileName(data));
        Assert.EndsWith("AppData" + Path.DirectorySeparatorChar + "Local", Path.GetDirectoryName(data));
    }

    [Fact]
    public void WebView2_and_logs_live_under_the_data_folder()
    {
        var data = AppFolders.DataFolder(Path.GetTempPath());
        Assert.Equal(data, Path.GetDirectoryName(AppFolders.WebView2Folder(data)));
        Assert.Equal(data, Path.GetDirectoryName(AppFolders.LogsFolder(data)));
    }

    [Fact]
    public void Self_test_folder_is_namespaced_under_the_temp_base()
    {
        var folder = AppFolders.SelfTestFolder(Path.GetTempPath(), "abc123");
        Assert.StartsWith(Path.GetTempPath(), folder);
        Assert.EndsWith("TrueBalance-selftest-abc123", folder);
    }
}

public class AppArgsTests
{
    [Fact]
    public void No_arguments_means_normal_start()
    {
        Assert.False(AppArgs.Parse(Array.Empty<string>()).IsSelfTest);
    }

    [Fact]
    public void The_self_test_flag_is_recognised()
    {
        Assert.True(AppArgs.Parse(new[] { "--self-test" }).IsSelfTest);
    }

    [Fact]
    public void Other_arguments_mean_normal_start()
    {
        Assert.False(AppArgs.Parse(new[] { "open", "--books" }).IsSelfTest);
    }

    [Fact]
    public void The_self_test_flag_wins_among_other_arguments()
    {
        Assert.True(AppArgs.Parse(new[] { "--books", "--self-test" }).IsSelfTest);
    }
}
