namespace TrueBalance.Tests.Networking;

/// <summary>
/// Source scan: the only places that may build an HttpClient are the network gate
/// (the approved host, locked) and the desktop self-test (127.0.0.1 only).
/// </summary>
public class NoRawHttpClientTests
{
    private static readonly string[] Banned = { "new HttpClient", "HttpClientFactory", "AddHttpClient" };
    private static readonly string[] Allowed = { "LocalNetworkGate.cs", "SelfTestRunner.cs" };

    [Fact]
    public void Only_the_gate_and_the_self_test_create_http_clients()
    {
        var src = SourceFolder();
        var hits = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(file => !Allowed.Contains(Path.GetFileName(file)))
            .Where(file => Banned.Any(text => File.ReadAllText(file).Contains(text, StringComparison.Ordinal)))
            .Select(file => Path.GetRelativePath(src, file))
            .ToArray();

        Assert.Empty(hits);
    }

    [Fact]
    public void The_scan_looks_at_real_source_and_the_two_allowed_files_exist()
    {
        var src = SourceFolder();
        foreach (var name in Allowed)
            Assert.NotEmpty(Directory.GetFiles(src, name, SearchOption.AllDirectories));
    }

    [Fact]
    public void The_pdf_library_references_no_network_assemblies()
    {
        // The PDF library is split over several UglyToad.* assemblies; check each one it loads.
        var seen = new HashSet<string>();
        var queue = new Queue<System.Reflection.Assembly>();
        queue.Enqueue(typeof(UglyToad.PdfPig.PdfDocument).Assembly);
        var network = new List<string>();
        while (queue.Count > 0)
        {
            var assembly = queue.Dequeue();
            if (!seen.Add(assembly.GetName().Name!))
                continue;
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var name = reference.Name ?? string.Empty;
                if (name.StartsWith("System.Net", StringComparison.Ordinal))
                    network.Add($"{assembly.GetName().Name} -> {name}");
                else if (name.StartsWith("UglyToad.", StringComparison.Ordinal))
                    queue.Enqueue(System.Reflection.Assembly.Load(reference));
            }
        }

        Assert.True(seen.Count >= 2, "the PDF library should be more than one assembly");
        Assert.Empty(network);
    }

    private static string SourceFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "OfflineCPA", "src");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("OfflineCPA/src was not found from the test output folder.");
    }
}
