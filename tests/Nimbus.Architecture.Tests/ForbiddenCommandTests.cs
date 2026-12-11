using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>modules.md 3.1.9 정적 검사: F-03이 쓰면 안 되는 DISM 인수와 폴더가 소스에 없어야 한다.</summary>
public class ForbiddenCommandTests
{
    // 금지 문자열 자체가 이 파일에 나타나지 않도록 조각으로 만든다.
    private static readonly string[] Forbidden =
    [
        "Reset" + "Base",
        "SoftwareDistribution" + @"\DataStore",
        "SoftwareDistribution" + "/DataStore",
    ];

    // 명령·삭제 대상을 만드는 코드만 검사한다. 정책 계층(Nimbus.Core의 L1 거부 목록)은 이 문자열을 '막기 위해' 갖고 있다.
    private static readonly string[] Scanned = ["Modules", "Nimbus.Platform.Windows", "Nimbus.Elevated"];

    [Fact]
    public void Command_and_cleanup_sources_never_contain_resetbase_or_the_update_datastore_path()
    {
        var violations = new List<string>();
        foreach (var file in Scanned.SelectMany(dir =>
            Directory.EnumerateFiles(Path.Combine(ProjectGraph.RepoRoot, "src", dir), "*.cs", SearchOption.AllDirectories)))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            violations.AddRange(Forbidden.Where(f => text.Contains(f, StringComparison.OrdinalIgnoreCase)).Select(f => $"{Path.GetFileName(file)}: {f}"));
        }

        Assert.Empty(violations);
    }
}
