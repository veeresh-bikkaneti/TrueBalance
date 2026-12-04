using System.Reflection;
using Application.Backups;
using Backend.Endpoints;
using NetArchTest.Rules;
using Xunit;

namespace TrueBalance.Tests.Backups;

/// <summary>
/// The hard rule: the backup feature never touches the network or AI. No type in
/// Application.Backups, Infrastructure.Backups or the backup endpoints may depend
/// on HTTP, sockets, WebClient, the network gate or an AI package, and no field or
/// constructor parameter of those types may be one.
/// </summary>
public class BackupArchitectureTests
{
    private static readonly string[] Forbidden =
    {
        "System.Net.Http",
        "System.Net.Sockets",
        "System.Net.WebClient",
        "System.Net.WebRequest",
        "System.Net.Dns",
        "System.Net.NetworkInformation",
        "System.Net.Security",
        "System.Net.Quic",
        "System.Diagnostics.Process",
        "Application.Networking",
        "Application.Ai",
    };

    [Fact]
    public void Backup_feature_has_no_network_or_ai_dependency()
    {
        var result = Types.InAssemblies(new[]
            {
                typeof(MakeBackup).Assembly,
                typeof(Infrastructure.Backups.BackupPaths).Assembly,
                typeof(BackupEndpoints).Assembly,
            })
            .That()
            .ResideInNamespaceMatching("^(Application|Infrastructure)\\.Backups$")
            .Or()
            .HaveName("BackupEndpoints")
            .ShouldNot()
            .HaveDependencyOnAny(Forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? Array.Empty<string>()));
    }

    [Fact]
    public void No_backup_type_has_an_http_or_gate_or_ai_member()
    {
        var assemblies = new[]
        {
            typeof(MakeBackup).Assembly,
            typeof(Infrastructure.Backups.BackupPaths).Assembly,
            typeof(BackupEndpoints).Assembly,
        };
        var offenders = new List<string>();
        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetTypes().Where(t =>
                         t.Namespace is "Application.Backups" or "Infrastructure.Backups"
                         || t.Name == "BackupEndpoints"))
            {
                foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    var text = member.ToString() ?? string.Empty;
                    if (text.Contains("HttpClient", StringComparison.Ordinal)
                        || text.Contains("INetworkGate", StringComparison.Ordinal)
                        || text.Contains("IAiAssist", StringComparison.Ordinal)
                        || text.Contains("System.Net.Sockets", StringComparison.Ordinal))
                    {
                        offenders.Add($"{type.FullName}.{member.Name}");
                    }
                }
            }
        }

        Assert.True(offenders.Count == 0, "Network/AI members in the backup feature: " + string.Join(", ", offenders));
    }
}
