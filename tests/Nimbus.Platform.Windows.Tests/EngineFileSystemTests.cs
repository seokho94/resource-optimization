using Nimbus.Core.Paths;
using Nimbus.Engine.Abstractions;
using Nimbus.Platform.Windows.Files;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

/// <summary>엔진 파일 추상화 어댑터: 허용 루트 기준 상대 경로 열거와 핸들 기반 삭제.</summary>
public sealed class EngineFileSystemTests : IDisposable
{
    private readonly string _sandbox = Path.Combine(Path.GetTempPath(), "nimbus-efs-" + Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly EngineFileSystem _fs;

    public EngineFileSystemTests()
    {
        _root = Path.Combine(_sandbox, "root");
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        _fs = new EngineFileSystem(AllowedRootSet.Create(new Dictionary<AllowedRootId, IReadOnlyList<string>>
        {
            [AllowedRootId.UserTemp] = [_root],
        }));
    }

    public void Dispose()
    {
        try { Directory.Delete(_sandbox, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<List<FileEntry>> ListAsync(string root = "UserTemp")
    {
        var list = new List<FileEntry>();
        await foreach (var e in _fs.EnumerateAsync(root, TestContext.Current.CancellationToken))
            list.Add(e);
        return list;
    }

    [Fact]
    public async Task Enumerates_files_with_paths_relative_to_the_allowed_root()
    {
        File.WriteAllText(Path.Combine(_root, "a.tmp"), "12345");
        File.WriteAllText(Path.Combine(_root, "sub", "b.tmp"), "1");

        var entries = await ListAsync();

        Assert.Contains(entries, e => e.RelativePath == "a.tmp" && e.Size == 5);
        Assert.Contains(entries, e => e.RelativePath == Path.Combine("sub", "b.tmp"));
    }

    [Fact]
    public async Task Unknown_or_unresolved_root_yields_nothing()
    {
        Assert.Empty(await ListAsync("NotARoot"));
        Assert.Empty(await ListAsync("WindowsTemp"));
    }

    [Fact]
    public void Deletes_an_unchanged_file_and_reports_gone_afterwards()
    {
        string path = Path.Combine(_root, "a.tmp");
        File.WriteAllText(path, "x");
        var entry = new FileEntry("a.tmp", 1, File.GetLastWriteTimeUtc(path), FileAttributes.Normal, false, 1);

        Assert.Equal(DeleteResult.Deleted, _fs.DeleteUnderRoot("UserTemp", entry, entry.LastWriteUtc));
        Assert.False(File.Exists(path));
        Assert.Equal(DeleteResult.Gone, _fs.DeleteUnderRoot("UserTemp", entry, entry.LastWriteUtc));
    }

    [Fact]
    public void A_file_changed_after_enumeration_is_kept()
    {
        string path = Path.Combine(_root, "a.tmp");
        File.WriteAllText(path, "x");
        var entry = new FileEntry("a.tmp", 1, File.GetLastWriteTimeUtc(path), FileAttributes.Normal, false, 1);
        File.SetLastWriteTimeUtc(path, entry.LastWriteUtc.AddMinutes(5));

        Assert.Equal(DeleteResult.Changed, _fs.DeleteUnderRoot("UserTemp", entry, entry.LastWriteUtc));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Relative_paths_that_escape_the_root_are_refused()
    {
        string outside = Path.Combine(_sandbox, "outside.txt");
        File.WriteAllText(outside, "x");
        var entry = new FileEntry(@"..\outside.txt", 1, File.GetLastWriteTimeUtc(outside), FileAttributes.Normal, false, 1);

        Assert.NotEqual(DeleteResult.Deleted, _fs.DeleteUnderRoot("UserTemp", entry, entry.LastWriteUtc));
        Assert.True(File.Exists(outside));
    }
}
