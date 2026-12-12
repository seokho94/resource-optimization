using Nimbus.Core.Platform;

namespace Nimbus.Testing.Fakes;

/// <summary>대용량 파일 탐색용 메모리 파일 시스템. 폴더 열거 호출을 기록하고 휴지통 이동(<see cref="FakeRecycleBin"/>)과 상태를 공유한다.</summary>
public sealed class FakeLargeFileSystem : ILargeFileSystem
{
    private readonly Dictionary<string, LargeFileDirEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, VolumeTrashInfo> _volumes = new(StringComparer.OrdinalIgnoreCase);

    public string DefaultRoot { get; set; } = @"C:\Users\tester";
    public List<string> SystemFolderList { get; } = [];
    public IReadOnlyList<string> SystemFolders => SystemFolderList;

    /// <summary>ListDirectory로 연 폴더 경로(재분석 지점을 따라가지 않았는지 확인한다).</summary>
    public List<string> Listed { get; } = [];

    /// <summary>스캔 호출이 시계를 움직이게 하는 훅(부분 결과 주기 테스트용).</summary>
    public Action? OnList { get; set; }

    public FakeLargeFileSystem AddDirectory(string path, FileAttributes extra = 0)
    {
        _entries[path] = new LargeFileDirEntry(NameOf(path), true, 0, DateTime.UnixEpoch, FileAttributes.Directory | extra);
        return this;
    }

    public FakeLargeFileSystem AddFile(string path, long size, FileAttributes attributes = FileAttributes.Normal, DateTime? lastWriteUtc = null)
    {
        _entries[path] = new LargeFileDirEntry(NameOf(path), false, size, lastWriteUtc ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), attributes);
        return this;
    }

    public FakeLargeFileSystem Deny(string directory)
    {
        _denied.Add(directory);
        return this;
    }

    public FakeLargeFileSystem SetVolume(string driveRoot, VolumeKind kind, bool nukeOnDelete = false)
    {
        _volumes[driveRoot] = new VolumeTrashInfo(kind, nukeOnDelete);
        return this;
    }

    public void Remove(string path) => _entries.Remove(path);

    /// <summary>파일 크기·수정 시각을 바꾼다(스캔 이후 변경 시나리오).</summary>
    public void Change(string path, long size, DateTime? lastWriteUtc = null)
    {
        var e = _entries[path];
        _entries[path] = e with { Size = size, LastWriteUtc = lastWriteUtc ?? e.LastWriteUtc };
    }

    public LargeFileDirListing ListDirectory(string path)
    {
        Listed.Add(path);
        OnList?.Invoke();
        if (_denied.Contains(path))
            return new LargeFileDirListing([], true);

        var prefix = path.EndsWith('\\') ? path : path + "\\";
        var children = _entries
            .Where(kv => kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && kv.Key.IndexOf('\\', prefix.Length) < 0)
            .Select(kv => kv.Value)
            .ToArray();
        return new LargeFileDirListing(children);
    }

    public LargeFileDirEntry? Probe(string fullPath) => _entries.TryGetValue(fullPath, out var e) ? e : null;

    public VolumeTrashInfo GetVolume(string fullPath) =>
        _volumes.TryGetValue(Path.GetPathRoot(fullPath) ?? "", out var v) ? v : new VolumeTrashInfo(VolumeKind.Fixed, false);

    private static string NameOf(string path) => path[(path.LastIndexOf('\\') + 1)..];
}

/// <summary>휴지통 이동 페이크. 성공하면 원래 경로를 파일 시스템에서 지우고 가짜 휴지통 항목 경로를 돌려준다.</summary>
public sealed class FakeRecycleBin(FakeLargeFileSystem fs) : IRecycleBin
{
    public List<string> Moved { get; } = [];

    /// <summary>true면 영구 삭제가 될 상황으로 보고 PreDeleteItem에서 취소한 것처럼 응답한다.</summary>
    public bool AbortAsPermanentDelete { get; set; }

    /// <summary>0이 아니면 그 HRESULT로 실패한다.</summary>
    public int FailWith { get; set; }

    public RecycleResult MoveToRecycleBin(string fullPath)
    {
        if (AbortAsPermanentDelete)
            return new RecycleResult(unchecked((int)0x80004004), null, true);
        if (FailWith != 0)
            return new RecycleResult(FailWith, null);

        Moved.Add(fullPath);
        fs.Remove(fullPath);
        return new RecycleResult(0, @"C:\$Recycle.Bin\S-1\$R" + Moved.Count);
    }
}
