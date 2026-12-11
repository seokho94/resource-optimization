using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>F-12는 업데이트를 실행하지 않는다: AppUpdate 모듈 소스에 설치·업그레이드 호출이 없어야 한다.</summary>
public class AppUpdateReadOnlyTests
{
    // 금지 문자열 자체가 이 파일에 나타나지 않도록 조각으로 만든다.
    private static readonly string[] Forbidden =
    [
        "UpgradePackage" + "Async",
        "InstallPackage" + "Async",
        "InstallOptions",
        "Process" + ".Start",
        "ProcessStartInfo",
        "HttpClient",
    ];

    [Fact]
    public void AppUpdate_module_never_calls_install_or_upgrade_apis()
    {
        var dir = Path.Combine(ProjectGraph.RepoRoot, "src", "Modules", "Nimbus.Modules.AppUpdate");
        var files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(files);

        var violations = files.SelectMany(f =>
        {
            var text = File.ReadAllText(f);
            return Forbidden.Where(s => text.Contains(s, StringComparison.Ordinal)).Select(s => $"{Path.GetFileName(f)}: {s}");
        });
        Assert.Empty(violations);
    }
}
