using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>modules.md 3.1.9 정적 검사: F-03이 쓰면 안 되는 DISM 인수·폴더와 F-23이 쓰면 안 되는 defrag /D 옵션이 소스에 없어야 한다.</summary>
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

    // F-23: defrag 전통 조각 모음 옵션(/D)은 SSD 쓰기를 늘리므로 금지한다(modules.md 3.8절). 따옴표 친 인수 "/D" 또는 defrag 명령줄 뒤의 /D.
    private static readonly System.Text.RegularExpressions.Regex DefragTraditionalFlag = new(
        @"""/D""|defrag(\.exe)?[""']?[^\r\n]*\s/D(\s|""|$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);

    internal static bool UsesDefragTraditionalFlag(string source) => DefragTraditionalFlag.IsMatch(source);

    [Fact]
    public void Command_sources_never_pass_the_defrag_D_option()
    {
        var violations = Scanned
            .SelectMany(dir => Directory.EnumerateFiles(Path.Combine(ProjectGraph.RepoRoot, "src", dir), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => UsesDefragTraditionalFlag(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("info.ArgumentList.Add(\"/D\");")]
    [InlineData("var line = \"defrag.exe C: /D\";")]
    [InlineData("Run(\"defrag\", \"C: /d /U\");")]
    public void The_defrag_D_check_flags_violation_samples(string sample) => Assert.True(UsesDefragTraditionalFlag(sample));

    [Theory]
    [InlineData("return [Volume, \"/O\", \"/U\"];")]
    [InlineData("var line = \"defrag.exe C: /O /U\";")]
    [InlineData("Run(\"dism\", \"/Online /Disable-Feature\");")]
    public void The_defrag_D_check_allows_the_fixed_optimize_arguments(string sample) => Assert.False(UsesDefragTraditionalFlag(sample));
}
