using System.Runtime.CompilerServices;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Testing.Fakes;

/// <summary>
/// 메모리 파일 시스템. 허용 루트 ID(예: "temp") 아래 상대 경로로 항목을 둔다.
/// 재분석 지점(<see cref="FileAttributes.ReparsePoint"/>)·하드 링크 수·잠긴 파일을 흉내 낸다.
/// </summary>
public sealed class MemoryFileSystem : IFileSystemReader, IFileSystemWriter
{
    private sealed class Node
    {
        public required string DisplayPath { get; init; }
        public required long Size { get; set; }
        public required DateTime LastWriteUtc { get; set; }
        public FileAttributes Attributes { get; set; } = FileAttributes.Normal;
        public bool IsReparsePoint { get; set; }
        public int LinkCount { get; set; } = 1;
        public bool Locked { get; set; }
        public bool AccessDenied { get; set; }
    }

    private readonly Dictionary<(string Root, string Path), Node> _nodes = [];
    private readonly Dictionary<string, long> _freeSpace = new(StringComparer.OrdinalIgnoreCase);
    private readonly FaultInjector _faults;

    public MemoryFileSystem(FaultInjector? faults = null) => _faults = faults ?? new FaultInjector();

    /// <summary>성공한 삭제 기록. 형식 "delete:root:relativePath".</summary>
    public List<string> WriteLog { get; } = [];

    /// <summary>다른 페이크와 호출 순서를 함께 기록할 때 쓰는 목록("delete:루트:경로").</summary>
    public List<string>? EventSink { get; set; }

    private static (string, string) Key(string root, string path) =>
        (root, path.Replace('/', '\\').TrimStart('\\').ToUpperInvariant());

    public MemoryFileSystem AddFile(string root, string relativePath, long size, DateTime lastWriteUtc)
    {
        _nodes[Key(root, relativePath)] = new Node { DisplayPath = relativePath, Size = size, LastWriteUtc = lastWriteUtc };
        return this;
    }

    /// <summary>재분석 지점(정션·심볼릭 링크 등)을 추가한다. 열거에는 보이며 IsReparsePoint가 표시된다.</summary>
    public MemoryFileSystem AddReparsePoint(string root, string relativePath, DateTime lastWriteUtc)
    {
        AddFile(root, relativePath, 0, lastWriteUtc);
        var n = Get(root, relativePath);
        n.IsReparsePoint = true;
        n.Attributes |= FileAttributes.ReparsePoint;
        return this;
    }

    public MemoryFileSystem SetHardLinks(string root, string relativePath, int linkCount)
    {
        Get(root, relativePath).LinkCount = linkCount;
        return this;
    }

    /// <summary>다른 프로세스가 연 것처럼 삭제를 <see cref="DeleteResult.Locked"/>로 막는다.</summary>
    public MemoryFileSystem Lock(string root, string relativePath, bool locked = true)
    {
        Get(root, relativePath).Locked = locked;
        return this;
    }

    public MemoryFileSystem DenyAccess(string root, string relativePath, bool denied = true)
    {
        Get(root, relativePath).AccessDenied = denied;
        return this;
    }

    /// <summary>삭제 시도 사이에 외부 프로그램이 파일을 바꾼 상황을 흉내 낸다.</summary>
    public MemoryFileSystem Touch(string root, string relativePath, DateTime lastWriteUtc)
    {
        Get(root, relativePath).LastWriteUtc = lastWriteUtc;
        return this;
    }

    public MemoryFileSystem SetVolumeFreeSpace(string volume, long bytes)
    {
        _freeSpace[volume] = bytes;
        return this;
    }

    public bool Exists(string root, string relativePath) => _nodes.ContainsKey(Key(root, relativePath));

    private Node Get(string root, string path) =>
        _nodes.TryGetValue(Key(root, path), out var n) ? n : throw new FileNotFoundException($"{root}:{path}");

    public async IAsyncEnumerable<FileEntry> EnumerateAsync(string allowedRootId, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        var items = _nodes.Where(p => p.Key.Root == allowedRootId).OrderBy(p => p.Key.Path, StringComparer.Ordinal).Select(p => p.Value).ToArray();
        foreach (var node in items)
        {
            ct.ThrowIfCancellationRequested();
            yield return new FileEntry(node.DisplayPath, node.Size, node.LastWriteUtc, node.Attributes, node.IsReparsePoint, node.LinkCount);
        }
    }

    public long GetVolumeFreeSpace(string volume) => _freeSpace.GetValueOrDefault(volume);

    private readonly Dictionary<string, string> _rootPaths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _fileSizes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>허용 루트 ID가 가리키는 전체 경로를 지정한다(<see cref="ResolveRootPath"/>용).</summary>
    public MemoryFileSystem SetRootPath(string root, string fullPath)
    {
        _rootPaths[root] = fullPath;
        return this;
    }

    /// <summary>허용 루트 밖 파일(예: 설치 폴더의 실행 파일)의 크기를 지정한다.</summary>
    public MemoryFileSystem SetFileSize(string fullPath, long size)
    {
        _fileSizes[fullPath] = size;
        return this;
    }

    public string? ResolveRootPath(string allowedRootId) => _rootPaths.GetValueOrDefault(allowedRootId);

    public long? GetFileSize(string fullPath)
    {
        if (_fileSizes.TryGetValue(fullPath, out var size)) return size;
        foreach (var (root, rootPath) in _rootPaths)
        {
            var prefix = rootPath.TrimEnd('\\') + "\\";
            if (fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && _nodes.TryGetValue(Key(root, fullPath[prefix.Length..]), out var node))
                return node.Size;
        }

        return null;
    }

    public DeleteResult DeleteUnderRoot(string allowedRootId, FileEntry entry, DateTime expectedLastWriteUtc)
    {
        var key = Key(allowedRootId, entry.RelativePath);
        if (!_nodes.TryGetValue(key, out var node)) return DeleteResult.Gone;
        if (node.AccessDenied) return DeleteResult.AccessDenied;
        if (node.Locked) return DeleteResult.Locked;
        if (node.LastWriteUtc != expectedLastWriteUtc) return DeleteResult.Changed;
        _faults.BeforeWrite();
        _nodes.Remove(key);
        WriteLog.Add($"delete:{allowedRootId}:{entry.RelativePath}");
        EventSink?.Add($"delete:{allowedRootId}:{entry.RelativePath}");
        return DeleteResult.Deleted;
    }

    /// <summary>상태 비교용 정렬된 텍스트 스냅숏.</summary>
    public IReadOnlyList<string> Snapshot() =>
        _nodes.OrderBy(p => p.Key.Root, StringComparer.Ordinal).ThenBy(p => p.Key.Path, StringComparer.Ordinal)
            .Select(p => $"{p.Key.Root}:{p.Key.Path}|{p.Value.Size}|{p.Value.LastWriteUtc:O}|{p.Value.Attributes}|r={p.Value.IsReparsePoint}|l={p.Value.LinkCount}|lock={p.Value.Locked}")
            .ToArray();
}
