using System.Xml.Linq;
using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>S-15 화면 보호 규칙: 화면·ViewModel·서비스에 영구 삭제 경로가 없고, 표·트리맵 요소에 접근성 이름이 있다.</summary>
public class LargeFilesScreenTests
{
    private static readonly string UiDir = Path.Combine(ProjectGraph.RepoRoot, "src", "Nimbus.Ui");

    // 금지 문자열 자체가 이 파일에 나타나지 않도록 조각으로 만든다.
    private static readonly string[] ForbiddenApis =
    [
        "File." + "Delete", "Directory." + "Delete", "FileInfo." + "Delete", "DeleteFile" + "W", "FileDisposition" + "Info",
        "IFileSystem" + "Writer", "SHFileOperation", "FOF_ALLOWUNDO" + " = 0", "Delete" + "Command", "Permanent" + "Delete" + "Command",
    ];

    private static readonly string[] SourceFiles =
    [
        Path.Combine("ViewModels", "LargeFilesViewModel.cs"),
        Path.Combine("ViewModels", "TreemapLayout.cs"),
        Path.Combine("Services", "LargeFilesService.cs"),
    ];

    private static XElement LargeFilesRoot()
    {
        var doc = XDocument.Load(Path.Combine(UiDir, "Views", "MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return doc.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "LargeFilesRoot");
    }

    private static string? Auto(XElement e) => (string?)e.Attributes().FirstOrDefault(a => a.Name.LocalName == "AutomationProperties.Name");

    [Fact]
    public void Screen_sources_have_no_permanent_delete_api()
    {
        var violations = SourceFiles.SelectMany(f =>
        {
            var text = File.ReadAllText(Path.Combine(UiDir, f));
            return ForbiddenApis.Where(s => text.Contains(s, StringComparison.Ordinal)).Select(s => $"{f}: {s}");
        });

        Assert.Empty(violations);
    }

    [Fact]
    public void Screen_xaml_has_no_delete_binding_or_button()
    {
        var root = LargeFilesRoot();
        var attributes = root.DescendantsAndSelf().SelectMany(e => e.Attributes()).Select(a => a.Value);

        Assert.DoesNotContain(attributes, v => v.Contains("Delete", StringComparison.OrdinalIgnoreCase) || v.Contains("Permanent", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Screen_resource_strings_offer_no_permanent_delete_action()
    {
        foreach (var culture in new[] { "ko-KR", "en-US" })
        {
            var resx = UiStaticChecks.LoadResx(Path.Combine(UiDir, "Resources", $"Strings.{culture}.resx"));
            Assert.DoesNotContain(resx.Where(p => p.Key.StartsWith("LF_", StringComparison.Ordinal)),
                p => p.Value.Contains("영구 삭제", StringComparison.Ordinal) || p.Value.Contains("permanently delete", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Table_treemap_and_their_parts_have_automation_names()
    {
        var root = LargeFilesRoot();

        var grid = root.Descendants().Single(e => e.Name.LocalName == "DataGrid");
        Assert.False(string.IsNullOrWhiteSpace(Auto(grid)), "표(DataGrid)에 AutomationProperties.Name이 없다");

        var treemap = root.Descendants().Where(e => e.Name.LocalName == "ItemsControl" && e.Attributes().Any(a => a.Name.LocalName == "ItemsSource" && a.Value.Contains("Tiles", StringComparison.Ordinal))).ToList();
        var tiles = Assert.Single(treemap);
        Assert.False(string.IsNullOrWhiteSpace(Auto(tiles)), "트리맵 ItemsControl에 AutomationProperties.Name이 없다");

        var tileButton = tiles.Descendants().Single(e => e.Name.LocalName == "Button");
        Assert.False(string.IsNullOrWhiteSpace(Auto(tileButton)), "트리맵 타일에 AutomationProperties.Name이 없다");

        var checkBox = root.Descendants().Single(e => e.Name.LocalName == "CheckBox");
        Assert.False(string.IsNullOrWhiteSpace(Auto(checkBox)), "담기 체크박스에 AutomationProperties.Name이 없다");

        var breadcrumbs = root.Descendants().Single(e => e.Name.LocalName == "ItemsControl" && e.Attributes().Any(a => a.Name.LocalName == "ItemsSource" && a.Value.Contains("Breadcrumbs", StringComparison.Ordinal)));
        Assert.False(string.IsNullOrWhiteSpace(Auto(breadcrumbs)), "브레드크럼에 AutomationProperties.Name이 없다");
    }

    [Fact]
    public void Treemap_can_be_hidden_and_the_table_is_not_inside_it()
    {
        var root = LargeFilesRoot();
        var panel = root.Descendants().Single(e => e.Name.LocalName == "StackPanel"
            && e.Attributes().Any(a => a.Name.LocalName == "Visibility" && a.Value.Contains("IsTreemapVisible", StringComparison.Ordinal)));

        Assert.DoesNotContain(panel.Descendants(), e => e.Name.LocalName == "DataGrid");
        Assert.Contains(panel.Descendants(), e => e.Name.LocalName == "ItemsControl");
    }
}
