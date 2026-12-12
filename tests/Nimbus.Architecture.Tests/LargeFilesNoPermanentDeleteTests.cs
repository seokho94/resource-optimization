using Xunit;

namespace Nimbus.Architecture.Tests;

/// <summary>F-14 보호 규칙(modules.md 3.6.5): 대용량 파일 모듈에는 영구 삭제 경로가 없다. IFileSystemWriter·FileDispositionInfo·삭제 API를 쓰지 않는다.</summary>
public class LargeFilesNoPermanentDeleteTests
{
    // 금지 문자열 자체가 이 파일에 나타나지 않도록 조각으로 만든다.
    private static readonly string[] Forbidden =
    [
        "IFileSystem" + "Writer",
        "FileDisposition" + "Info",
        "FileWriter",
        "DeleteUnder" + "Root",
        "File." + "Delete",
        "Directory." + "Delete",
        "FileInfo." + "Delete",
        "DeleteFile" + "W",
        "SetFileInformation" + "ByHandle",
    ];

    private static string[] SourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(ProjectGraph.RepoRoot, "src", "Modules", "Nimbus.Modules.LargeFiles"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();

    [Fact]
    public void LargeFiles_module_sources_have_no_permanent_delete_api()
    {
        var files = SourceFiles();
        Assert.NotEmpty(files);

        var violations = files.SelectMany(f =>
        {
            var text = File.ReadAllText(f);
            return Forbidden.Where(s => text.Contains(s, StringComparison.Ordinal)).Select(s => $"{Path.GetFileName(f)}: {s}");
        });
        Assert.Empty(violations);
    }
}
