using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>
/// modules.md 3.8절 F-25 보호 규칙: 글꼴 다듬기 SPI 상수와 UserPreferencesMask 직접 쓰기는 소스에 있으면 안 된다.
/// 빌드 쪽 차단은 build/BannedSymbols.txt(RS0030), 이 검사는 문자열 수준 이중 방어다(CsWin32 열거형을 거치지 않는 상수·레지스트리 이름까지 잡는다).
/// </summary>
public class FontSmoothingBanTests
{
    // 금지 토큰 자체가 이 파일에 나타나지 않도록 조각으로 만든다.
    private static readonly string[] Forbidden =
    [
        "SPI_SET" + "FONTSMOOTHING",
        "SPI_SET" + "FONTSMOOTHINGTYPE",
        "SPI_SET" + "FONTSMOOTHINGCONTRAST",
        "SPI_SET" + "FONTSMOOTHINGORIENTATION",
        "UserPreferences" + "Mask",
    ];

    internal static IReadOnlyList<string> FindViolations(string source) =>
    [
        .. source.Split('\n')
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)) // 규칙을 설명하는 주석은 허용
            .SelectMany(line => Forbidden.Where(f => line.Contains(f, StringComparison.OrdinalIgnoreCase)))
            .Distinct(),
    ];

    [Fact]
    public void Source_never_uses_font_smoothing_constants_or_the_preferences_mask()
    {
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(ProjectGraph.RepoRoot, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            violations.AddRange(FindViolations(File.ReadAllText(file)).Select(v => $"{Path.GetFileName(file)}: {v}"));
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Native_methods_list_does_not_request_the_font_smoothing_constants()
    {
        var text = File.ReadAllText(Path.Combine(ProjectGraph.RepoRoot, "src", "Nimbus.Platform.Windows", "NativeMethods.txt"));
        Assert.Empty(FindViolations(text));
    }

    [Theory]
    [InlineData("PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SET" + "FONTSMOOTHING, 1, null, 0);")]
    [InlineData("const uint Action = SPI_SET" + "FONTSMOOTHINGTYPE;")]
    [InlineData("key.SetValue(\"UserPreferences" + "Mask\", bytes);")]
    [InlineData("var name = \"userpreferences" + "mask\";")] // 대소문자 무시
    public void Violation_samples_are_detected(string sample) => Assert.NotEmpty(FindViolations(sample));

    [Theory]
    [InlineData("PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETDROPSHADOW, 0, null, 0);")]
    [InlineData("// SPI_SET" + "FONTSMOOTHING은 어떤 프리셋에도 없다")]
    public void Clean_samples_pass(string sample) => Assert.Empty(FindViolations(sample));

    [Fact]
    public void Build_banned_symbols_list_blocks_the_font_smoothing_enum_members()
    {
        var text = File.ReadAllText(Path.Combine(ProjectGraph.RepoRoot, "build", "BannedSymbols.txt"));
        Assert.Contains("SPI_SET" + "FONTSMOOTHING;", text, StringComparison.Ordinal);
        Assert.Contains("SPI_SET" + "FONTSMOOTHINGTYPE;", text, StringComparison.Ordinal);
    }
}
