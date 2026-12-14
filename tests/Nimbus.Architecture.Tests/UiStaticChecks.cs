using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Nimbus.Architecture.Tests;

/// <summary>XAML·resx를 파일 그대로 읽어 접근성·다국어·금지 표현 위반을 찾는다(WPF 의존 없음). 위반은 사람이 읽을 문자열로 돌려준다.</summary>
internal static class UiStaticChecks
{
    private static readonly HashSet<string> Interactive = new(StringComparer.Ordinal)
    {
        "Button", "RepeatButton", "ToggleButton", "RadioButton", "CheckBox", "ComboBox", "ListBox", "ListView",
        "DataGrid", "TextBox", "PasswordBox", "Slider", "TabItem", "MenuItem", "Hyperlink", "TreeView",
    };

    // Content/Header 자체가 접근성 이름이 되는 컨트롤(목록·입력 컨트롤은 명시 이름이 필요하다)
    private static readonly HashSet<string> NamedByContent = new(StringComparer.Ordinal)
    {
        "Button", "RepeatButton", "ToggleButton", "RadioButton", "CheckBox", "TabItem", "MenuItem",
    };

    // 표시 문자열이 붙는 속성. 값이 {…} 바인딩이 아니고 글자를 담으면 하드코딩이다.
    private static readonly string[] TextAttributes =
        ["Text", "Content", "Header", "ToolTip", "Title", "AutomationProperties.Name", "AutomationProperties.HelpText"];

    /// <summary>ui-ux.md 1.1절 금지 표현(과장·공포·할인 문구). resx 문자열에 적용한다.</summary>
    private static readonly Regex[] ForbiddenPhrases =
    [
        new(@"문제\s*[\d,]+\s*건", RegexOptions.Compiled),
        new(@"위험합니다|위험\s*!|위협합니다|위협\s*!", RegexOptions.Compiled),
        // '지금 최적화'는 S-14의 [지금 최적화] 버튼 문구라 허용하고, 재촉하는 문장('지금 최적화하세요')만 막는다.
        new(@"지금\s*바로\s*(해결|최적화)|지금\s*최적화\s*(하세요|하십시오|하지)", RegexOptions.Compiled),
        // N14: 게임 성능 수치 약속('FPS 20% 향상', '프레임 30% 증가')
        new(@"(fps|프레임)\s*(이|가|을|를)?[^\d.!?]{0,8}\+?\d+(\.\d+)?\s*%|\d+(\.\d+)?\s*%\s*(의\s*)?(fps|프레임)|(fps|프레임)[^.!?]{0,12}\d+\s*(배|x)\s*(향상|빨라|증가)", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new(@"(fps|frame\s*rates?)\s*(up\s*)?(by\s*|\+|boost(ed)?\s*(by\s*)?)\d+(\.\d+)?\s*%|\d+(\.\d+)?\s*%\s*(more|higher|better|faster)?\s*(fps|frame\s*rates?)", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new(@"느려(집니다|지고 있습니다)", RegexOptions.Compiled),
        new(@"\d+\s*%\s*(향상|빨라|개선)", RegexOptions.Compiled),
        new(@"레지스트리\s*오류|정크", RegexOptions.Compiled),
        new(@"최적화\s*완료\s*!|완벽합니다", RegexOptions.Compiled),
        new(@"마지막\s*기회|\d+\s*%\s*할인", RegexOptions.Compiled),
        new(@"해킹", RegexOptions.Compiled),
        new(@"업그레이드하고\s*보호", RegexOptions.Compiled),
        new(@"\bjunk\b|registry\s+errors?", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new(@"(at|in)\s+risk!|is\s+in\s+danger|act\s+now|last\s+chance|\d+\s*%\s*(faster|boost|off)", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new(@"fix\s+(it\s+)?now|hacked|upgrade\s+to\s+(stay\s+)?protected|perfectly\s+optimized", RegexOptions.Compiled | RegexOptions.IgnoreCase),
    ];

    public static IEnumerable<string> FindMissingAutomationNames(string xaml, string label)
    {
        foreach (var e in Parse(xaml).Descendants().Where(e => Interactive.Contains(e.Name.LocalName)))
        {
            if (HasAttr(e, "AutomationProperties.Name") || HasAttr(e, "AutomationProperties.LabeledBy")) continue;
            if (NamedByContent.Contains(e.Name.LocalName) && (HasAttr(e, "Content") || HasAttr(e, "Header"))) continue;
            yield return $"{label}: <{e.Name.LocalName}> (줄 {Line(e)}) AutomationProperties.Name 또는 Content가 없다";
        }
    }

    public static IEnumerable<string> FindHardcodedStrings(string xaml, string label)
    {
        foreach (var e in Parse(xaml).Descendants())
        {
            foreach (var a in e.Attributes().Where(a => TextAttributes.Contains(a.Name.LocalName, StringComparer.Ordinal)))
            {
                var v = a.Value.Trim();
                if (v.StartsWith('{') || !v.Any(char.IsLetter)) continue; // 바인딩·기호 글리프는 제외
                yield return $"{label}: <{e.Name.LocalName} {a.Name.LocalName}=\"{v}\"> (줄 {Line(e)}) 하드코딩 문자열";
            }
        }
    }

    // Run.Text의 기본 바인딩은 TwoWay라, 읽기 전용 인덱서(LocalizationService[...])에 붙이면 시작할 때 XamlParseException으로 죽는다.
    public static IEnumerable<string> FindTwoWayRunBindings(string xaml, string label)
    {
        foreach (var e in Parse(xaml).Descendants().Where(e => e.Name.LocalName == "Run"))
        {
            var text = e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Text")?.Value;
            if (text is null || !text.StartsWith("{Binding", StringComparison.Ordinal)) continue;
            if (text.Contains("Mode=OneWay", StringComparison.Ordinal) || text.Contains("Mode=OneTime", StringComparison.Ordinal)) continue;
            yield return $"{label}: <Run Text=\"{text}\"> (줄 {Line(e)}) Mode=OneWay가 없다";
        }
    }

    public static IEnumerable<string> FindForbiddenPhrases(IEnumerable<(string Where, string Text)> strings)
    {
        foreach (var (where, text) in strings)
            foreach (var rx in ForbiddenPhrases)
                if (rx.Match(text) is { Success: true } m)
                    yield return $"{where}: 금지 표현 '{m.Value}'";
    }

    public static IEnumerable<string> FindKeyMismatches(IReadOnlyDictionary<string, string> ko, IReadOnlyDictionary<string, string> en)
    {
        foreach (var k in ko.Keys.Except(en.Keys, StringComparer.Ordinal)) yield return $"en-US에 키 없음: {k}";
        foreach (var k in en.Keys.Except(ko.Keys, StringComparer.Ordinal)) yield return $"ko-KR에 키 없음: {k}";
        foreach (var p in ko.Concat(en).Where(p => string.IsNullOrWhiteSpace(p.Value))) yield return $"빈 값: {p.Key}";
        foreach (var k in ko.Keys.Intersect(en.Keys, StringComparer.Ordinal).Where(k => PlaceholderSet(ko[k]) != PlaceholderSet(en[k])))
            yield return $"자리표시자({{0}} 등) 불일치: {k}";
    }

    public static Dictionary<string, string> LoadResx(string path) =>
        XDocument.Load(path).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "", StringComparer.Ordinal);

    private static XDocument Parse(string xaml) => XDocument.Parse(xaml, LoadOptions.SetLineInfo);

    private static string PlaceholderSet(string s) =>
        string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order(StringComparer.Ordinal));

    private static bool HasAttr(XElement e, string name) =>
        e.Attributes().Any(a => a.Name.LocalName == name && !string.IsNullOrWhiteSpace(a.Value));

    private static int Line(XElement e) => e is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;
}
