using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>M1 완료 점검의 자동 검사: 접근성 이름·ko/en 키 일치·하드코딩 문자열·금지 표현(ui-ux.md 1.1절). 내레이터 실기는 T6 사람 확인.</summary>
public class UiStaticCheckTests
{
    private static readonly string UiDir = Path.Combine(ProjectGraph.RepoRoot, "src", "Nimbus.Ui");

    private static IEnumerable<string> XamlFiles()
    {
        var sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(UiDir, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"));
    }

    // 디자인 시스템 사전(Themes/)을 뺀 화면 XAML
    private static IEnumerable<string> ScreenXamlFiles()
    {
        var themes = Path.Combine(UiDir, "Themes") + Path.DirectorySeparatorChar;
        return XamlFiles().Where(f => !f.StartsWith(themes, StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, string> Resx(string culture) =>
        UiStaticChecks.LoadResx(Path.Combine(UiDir, "Resources", culture == "" ? "Strings.resx" : $"Strings.{culture}.resx"));

    private static string Xaml(string body) =>
        $"<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">{body}</Window>";

    // ── 현재 코드 ──

    [Fact]
    public void Xaml_files_exist() => Assert.NotEmpty(XamlFiles());

    [Fact]
    public void Interactive_elements_have_automation_names() =>
        Assert.Empty(XamlFiles().SelectMany(f => UiStaticChecks.FindMissingAutomationNames(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Resx_ko_and_en_have_the_same_keys() =>
        Assert.Empty(UiStaticChecks.FindKeyMismatches(Resx("ko-KR"), Resx("en-US")));

    [Fact]
    public void Neutral_resx_matches_ko_keys() =>
        Assert.Equal(Resx("ko-KR").Keys.Order(StringComparer.Ordinal), Resx("").Keys.Order(StringComparer.Ordinal));

    [Fact]
    public void Xaml_has_no_hardcoded_strings() =>
        Assert.Empty(XamlFiles().SelectMany(f => UiStaticChecks.FindHardcodedStrings(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Run_text_bindings_are_one_way() =>
        Assert.Empty(XamlFiles().SelectMany(f => UiStaticChecks.FindTwoWayRunBindings(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Design_system_dictionaries_exist() =>
        Assert.All(new[] { "DesignSystem.xaml", "Tokens.xaml", "Typography.xaml", "Surfaces.xaml", "Controls.xaml" },
            f => Assert.True(File.Exists(Path.Combine(UiDir, "Themes", f)), $"Themes/{f} 없음"));

    [Fact]
    public void Screen_xaml_uses_design_system_for_typography_and_color() =>
        Assert.Empty(ScreenXamlFiles().SelectMany(f => UiStaticChecks.FindInlineStyling(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Spacing_is_a_multiple_of_four() =>
        Assert.Empty(XamlFiles().SelectMany(f => UiStaticChecks.FindOffGridSpacing(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Xaml_has_no_emoji() =>
        Assert.Empty(XamlFiles().SelectMany(f => UiStaticChecks.FindEmoji(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Windows_do_not_override_app_theme_mode() =>
        Assert.Empty(ScreenXamlFiles().SelectMany(f => UiStaticChecks.FindWindowThemeMode(File.ReadAllText(f), Path.GetFileName(f))));

    [Fact]
    public void Strings_have_no_forbidden_phrases()
    {
        var strings = new[] { "", "ko-KR", "en-US" }
            .SelectMany(c => Resx(c).Select(p => ($"Strings.{c}.resx:{p.Key}", p.Value)));
        Assert.Empty(UiStaticChecks.FindForbiddenPhrases(strings));
    }

    // ── 일부러 넣은 위반 샘플: 검사가 실패해야 한다 ──

    [Fact]
    public void Sample_elements_without_name_are_flagged()
    {
        var bad = Xaml("<Button Command=\"{Binding X}\" /><ComboBox /><DataGrid />");
        Assert.Equal(3, UiStaticChecks.FindMissingAutomationNames(bad, "s").Count());
    }

    [Fact]
    public void Sample_named_elements_pass()
    {
        var ok = Xaml("<Button Content=\"{Binding X}\" /><ComboBox AutomationProperties.Name=\"{Binding Y}\" /><TextBox AutomationProperties.LabeledBy=\"{Binding Z}\" />");
        Assert.Empty(UiStaticChecks.FindMissingAutomationNames(ok, "s"));
    }

    [Fact]
    public void Sample_key_mismatch_is_flagged()
    {
        var ko = new Dictionary<string, string> { ["A"] = "가", ["B"] = "나 {0}", ["C"] = "다" };
        var en = new Dictionary<string, string> { ["A"] = "a", ["B"] = "b", ["D"] = "" };
        var found = UiStaticChecks.FindKeyMismatches(ko, en).ToArray();
        Assert.Contains(found, m => m.Contains("en-US에 키 없음: C"));
        Assert.Contains(found, m => m.Contains("ko-KR에 키 없음: D"));
        Assert.Contains(found, m => m.Contains("빈 값: D"));
        Assert.Contains(found, m => m.Contains("자리표시자") && m.Contains('B'));
    }

    [Fact]
    public void Sample_hardcoded_strings_are_flagged_but_bindings_and_glyphs_are_not()
    {
        var bad = Xaml("<TextBlock Text=\"안녕하세요\" /><Button Content=\"OK\" /><TextBlock Text=\"{Binding X}\" /><TextBlock Text=\"&#x2192;\" />");
        Assert.Equal(2, UiStaticChecks.FindHardcodedStrings(bad, "s").Count());
    }

    [Fact]
    public void Sample_two_way_run_binding_is_flagged()
    {
        var xaml = Xaml("<TextBlock><Run Text=\"{Binding [K], Source={x:Static loc:L.Instance}}\" /><Run Text=\"{Binding V, Mode=OneWay}\" /></TextBlock>");
        Assert.Single(UiStaticChecks.FindTwoWayRunBindings(xaml, "s"));
    }

    [Fact]
    public void Sample_inline_typography_and_colors_are_flagged_but_resources_are_not()
    {
        var bad = Xaml("<TextBlock FontSize=\"16\" FontWeight=\"SemiBold\" Foreground=\"Black\" />"
            + "<Border BorderBrush=\"#FF0000\"><Border.Style><Style><Setter Property=\"Control.FontSize\" Value=\"13\" /></Style></Border.Style></Border>"
            + "<TextBlock Style=\"{StaticResource Nimbus.Text.Body}\" Foreground=\"{DynamicResource TextFillColorSecondaryBrush}\" />");
        Assert.Equal(5, UiStaticChecks.FindInlineStyling(bad, "s").Count());
    }

    [Fact]
    public void Sample_off_grid_spacing_is_flagged()
    {
        var xaml = Xaml("<Border Margin=\"0,2,8,0\" Padding=\"8,4\"><Border.Style><Style><Setter Property=\"Margin\" Value=\"6\" /></Style></Border.Style></Border>"
            + "<Border Margin=\"{StaticResource Nimbus.Margin.CardGap}\" />");
        Assert.Equal(2, UiStaticChecks.FindOffGridSpacing(xaml, "s").Count());
    }

    [Fact]
    public void Sample_emoji_is_flagged_but_text_arrows_are_not()
    {
        var xaml = Xaml("<TextBlock Text=\"&#x1F6E1;\" /><TextBlock Text=\"&#x2705;\" /><TextBlock Text=\"&#x2192;\" /><TextBlock Text=\"&#xE7EF;\" />");
        Assert.Equal(2, UiStaticChecks.FindEmoji(xaml, "s").Count());
    }

    [Fact]
    public void Sample_window_theme_mode_is_flagged()
    {
        Assert.Single(UiStaticChecks.FindWindowThemeMode("<Window xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ThemeMode=\"System\" />", "s"));
        Assert.Empty(UiStaticChecks.FindWindowThemeMode(Xaml(""), "s"));
    }

    [Theory]
    [InlineData("문제 1,234건 발견")]
    [InlineData("PC가 위험합니다!")]
    [InlineData("지금 바로 해결하지 않으면 느려집니다")]
    [InlineData("PC 속도 300% 향상")]
    [InlineData("정크 레지스트리 정리")]
    [InlineData("최적화 완료! 완벽합니다")]
    [InlineData("마지막 기회! 80% 할인")]
    [InlineData("설정이 해킹되었을 수 있습니다")]
    [InlineData("Your PC is at risk! Act now")]
    [InlineData("Clean junk files")]
    [InlineData("Boost speed 300% faster")]
    [InlineData("FPS 20% 향상")]
    [InlineData("게임 FPS가 최대 30% 올라갑니다")]
    [InlineData("프레임 25% 증가")]
    [InlineData("Get 20% more FPS")]
    [InlineData("FPS up by 20%")]
    [InlineData("Boost FPS 15%")]
    public void Sample_forbidden_phrases_are_flagged(string text) =>
        Assert.NotEmpty(UiStaticChecks.FindForbiddenPhrases([("sample", text)]));

    [Theory]
    [InlineData("정리할 수 있는 공간 3.2GB")]
    [InlineData("작업 중 문제가 생겨 중단했습니다.")]
    [InlineData("Worth checking: 2 items")]
    [InlineData("지금 최적화")]
    [InlineData("Optimize now")]
    [InlineData("대부분 PC에서 기본으로 켜져 있습니다.")]
    public void Sample_calm_phrases_pass(string text) =>
        Assert.Empty(UiStaticChecks.FindForbiddenPhrases([("sample", text)]));
}
