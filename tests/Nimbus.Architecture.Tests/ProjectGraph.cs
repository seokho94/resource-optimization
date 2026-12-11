using System.Xml.Linq;

namespace Nimbus.Architecture.Tests;

/// <summary>저장소의 src/ 아래 csproj에서 읽은 프로젝트 참조 그래프(프로젝트 이름 → 직접 참조 이름).</summary>
internal static class ProjectGraph
{
    public static string RepoRoot { get; } = FindRepoRoot();

    public static IReadOnlyDictionary<string, string[]> LoadSrc()
    {
        var graph = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var csproj in Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.csproj", SearchOption.AllDirectories))
        {
            var doc = XDocument.Load(csproj);
            var refs = doc.Descendants("ProjectReference")
                .Select(e => (string?)e.Attribute("Include"))
                .Where(p => p is not null)
                .Select(p => Path.GetFileNameWithoutExtension(p!.Replace('\\', '/')))
                .ToArray();
            graph[Path.GetFileNameWithoutExtension(csproj)] = refs;
        }
        return graph;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Nimbus.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Nimbus.slnx를 찾을 수 없습니다.");
    }
}
