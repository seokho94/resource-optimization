using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>Licensing 코드는 네트워크·장치 식별자를 쓰지 않는다(ADR-001: 서버 없음).</summary>
public class LicensingNoNetworkTests
{
    private static readonly string[] Forbidden =
    [
        "HttpClient", "System.Net", "WebClient", "Socket", "WebRequest", "ManagementObject", "MachineName", "MACAddress",
    ];

    [Fact]
    public void Licensing_sources_have_no_network_or_hardware_id_calls()
    {
        var dir = Path.Combine(ProjectGraph.RepoRoot, "src", "Nimbus.Core", "Licensing");
        var files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).ToArray();
        Assert.NotEmpty(files);
        var violations = files.SelectMany(f =>
        {
            var text = File.ReadAllText(f);
            return Forbidden.Where(s => text.Contains(s, StringComparison.Ordinal)).Select(s => $"{Path.GetFileName(f)}: {s}");
        });
        Assert.Empty(violations);
    }
}
