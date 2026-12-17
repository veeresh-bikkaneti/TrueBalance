namespace TrueBalance.Tests.Hosting;

/// <summary>
/// A Release app carries no developer tools. Swagger is Debug only: the package
/// takes no assets in Release and the code that uses it sits behind #if DEBUG.
/// </summary>
public class ReleaseContentsTests
{
    [Fact]
    public void Swagger_is_wired_for_Debug_builds_only()
    {
        var backend = Path.Combine(OfflineCpaFolder(), "src", "Backend");
        var project = File.ReadAllText(Path.Combine(backend, "Backend.csproj"));
        Assert.Matches(@"Swashbuckle\.AspNetCore"" Version=""[^""]+"" Condition=""'\$\(Configuration\)' == 'Debug'""", project);
        Assert.Matches(@"Swashbuckle\.AspNetCore"" Version=""[^""]+"" ExcludeAssets=""all"" Condition=""'\$\(Configuration\)' != 'Debug'""", project);

        var host = File.ReadAllText(Path.Combine(backend, "Hosting", "BackendHost.cs"));
        foreach (var call in new[] { "AddSwaggerGen()", "UseSwagger()", "UseSwaggerUI()" })
        {
            var at = host.IndexOf(call, StringComparison.Ordinal);
            Assert.True(at > 0, call + " is not in BackendHost.cs");
            var before = host[..at];
            Assert.True(before.LastIndexOf("#if DEBUG", StringComparison.Ordinal) > before.LastIndexOf("#endif", StringComparison.Ordinal),
                call + " must sit inside #if DEBUG");
        }
    }

    [Fact]
    public void A_Release_backend_does_not_reference_swashbuckle()
    {
#if DEBUG
        // Only a Release build can show this; CI runs the suite in Release.
        Assert.Contains("Swashbuckle", string.Join(",", ReferencedNames()), StringComparison.Ordinal);
#else
        Assert.DoesNotContain(ReferencedNames(), name => name.StartsWith("Swashbuckle", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "Swashbuckle*.dll"));
#endif
    }

    [Fact]
    public void Every_project_has_a_lock_file_and_pdfs_use_the_official_package()
    {
        var root = OfflineCpaFolder();
        Assert.Contains("<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>",
            File.ReadAllText(Path.Combine(root, "Directory.Build.props")));

        var projects = Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}"))
            .ToArray();
        Assert.True(projects.Length >= 6);
        foreach (var project in projects)
            Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(project)!, "packages.lock.json")),
                Path.GetFileName(project) + " has no packages.lock.json");

        var infrastructure = File.ReadAllText(Path.Combine(root, "src", "Infrastructure", "Infrastructure.csproj"));
        Assert.Contains("<PackageReference Include=\"PdfPig\" Version=\"0.1.", infrastructure);
        Assert.DoesNotContain("UglyToad.PdfPig", infrastructure);
    }

    private static IEnumerable<string> ReferencedNames()
        => typeof(Backend.Hosting.BackendHost).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);

    private static string OfflineCpaFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "OfflineCPA");
            if (Directory.Exists(Path.Combine(candidate, "src", "Backend")))
                return candidate;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("OfflineCPA was not found from the test output folder.");
    }
}
