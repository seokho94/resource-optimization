using Nimbus.Core.Paths;
using Nimbus.Core.Platform;

namespace Nimbus.Testing.Fakes;

/// <summary>
/// <see cref="IFileSystem"/>의 메모리 구현. 실제 구현과 같이 <see cref="AllowedPathGuard"/>를 거치고,
/// 재분석 지점은 따라가지 않는다(대상·경로 중간이면 거부, 열거·합산 중이면 건너뜀). 경로는 정규화된 전체 경로로 둔다.
/// </summary>
public sealed class FakeFileSystem(AllowedRootSet roots) : IFileSystem
{
    private sealed record Node(string Path, bool IsDirectory, long Size, DateTime LastWriteUtc, bool IsReparsePoint);

    private readonly Dictionary<string, Node> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _denied = new(StringComparer.OrdinalIgnoreCase);

    private static string Norm(string path) =>
        PathNormalizer.Normalize(path).Path ?? throw new ArgumentException($"올바르지 않은 경로: {path}", nameof(path));

    public FakeFileSystem AddDirectory(string path)
    {
        path = Norm(path);
        _nodes[path] = new Node(path, true, 0, default, false);
        return this;
    }

    public FakeFileSystem AddFile(string path, long size, DateTime? lastWriteUtc = null)
    {
        path = Norm(path);
        _nodes[path] = new Node(path, false, size, lastWriteUtc ?? default, false);
        return this;
    }

    /// <summary>정션·심볼릭 링크 등 재분석 지점(디렉터리처럼 보이며 아래에 항목을 둘 수 있다).</summary>
    public FakeFileSystem AddReparsePoint(string path)
    {
        path = Norm(path);
        _nodes[path] = new Node(path, true, 0, default, true);
        return this;
    }

    /// <summary>이 디렉터리를 열 수 없는 상황(접근 거부)을 만든다.</summary>
    public FakeFileSystem DenyAccess(string path)
    {
        _denied.Add(Norm(path));
        return this;
    }

    public DirectoryListing Enumerate(AllowedRootId root, string path, bool recursive, CancellationToken ct = default)
    {
        var (status, dir) = Resolve(root, path);
        if (status != PathAccessStatus.Ok)
            return DirectoryListing.Failed(status);
        if (!_nodes.TryGetValue(dir!, out var node) || !node.IsDirectory)
            return DirectoryListing.Failed(PathAccessStatus.NotFound);
        if (_denied.Contains(dir!))
            return DirectoryListing.Failed(PathAccessStatus.AccessDenied);

        var entries = new List<FileSystemEntry>();
        var skipped = 0;
        Walk(dir!, recursive, ct, entries.Add, ref skipped);
        entries.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return new DirectoryListing(PathAccessStatus.Ok, entries, skipped);
    }

    public DirectorySize GetSize(AllowedRootId root, string path, CancellationToken ct = default)
    {
        var (status, target) = Resolve(root, path);
        if (status != PathAccessStatus.Ok)
            return DirectorySize.Failed(status);
        if (!_nodes.TryGetValue(target!, out var node))
            return DirectorySize.Failed(PathAccessStatus.NotFound);
        if (!node.IsDirectory)
            return new DirectorySize(PathAccessStatus.Ok, node.Size, 1, 0);
        if (_denied.Contains(target!))
            return DirectorySize.Failed(PathAccessStatus.AccessDenied);

        long bytes = 0;
        var count = 0;
        var skipped = 0;
        Walk(target!, true, ct, e =>
        {
            if (!e.IsDirectory)
            {
                bytes += e.Size;
                count++;
            }
        }, ref skipped);
        return new DirectorySize(PathAccessStatus.Ok, bytes, count, skipped);
    }

    private (PathAccessStatus Status, string? Path) Resolve(AllowedRootId root, string path)
    {
        var guard = AllowedPathGuard.Check(roots, root, path);
        if (guard.Status == PathGuardStatus.InvalidPath)
            return (PathAccessStatus.InvalidPath, null);
        if (guard.Status == PathGuardStatus.OutsideAllowedRoot)
            return (PathAccessStatus.OutsideAllowedRoot, null);

        foreach (var step in AllowedPathGuard.ChainFromRoot(roots, root, guard.NormalizedPath!))
        {
            if (!_nodes.TryGetValue(step, out var node))
                return (PathAccessStatus.NotFound, null);
            if (node.IsReparsePoint)
                return (PathAccessStatus.ReparsePoint, null);
        }

        return (PathAccessStatus.Ok, guard.NormalizedPath);
    }

    private void Walk(string dir, bool recursive, CancellationToken ct, Action<FileSystemEntry> add, ref int skipped)
    {
        var children = _nodes.Values
            .Where(n => PathComparer.IsUnder(dir, n.Path, includeSelf: false)
                && PathNormalizer.GetSegments(n.Path).Length == PathNormalizer.GetSegments(dir).Length + 1)
            .OrderBy(n => n.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var child in children)
        {
            ct.ThrowIfCancellationRequested();
            if (child.IsReparsePoint)
            {
                skipped++;
                continue;
            }

            var attrs = child.IsDirectory ? FileAttributes.Directory : FileAttributes.Normal;
            add(new FileSystemEntry(child.Path, child.IsDirectory, child.Size, child.LastWriteUtc, attrs));
            if (child.IsDirectory && recursive && !_denied.Contains(child.Path))
                Walk(child.Path, true, ct, add, ref skipped);
        }
    }
}

/// <summary><see cref="IServiceControl"/>의 메모리 구현.</summary>
public sealed class FakeServiceControl : IServiceControl
{
    private readonly Dictionary<string, ServiceStatus> _services = new(StringComparer.OrdinalIgnoreCase);

    public FakeServiceControl Add(string name, ServiceRunState state, ServiceStartType startType)
    {
        _services[name] = new ServiceStatus(name, state, startType);
        return this;
    }

    public ServiceStatus? Query(string serviceName) => _services.GetValueOrDefault(serviceName);
}

/// <summary><see cref="IEventLogReader"/>의 메모리 구현. 조건(채널·ID·공급자·시각)에 맞는 항목을 최신순으로 돌려준다.</summary>
public sealed class FakeEventLogReader : IEventLogReader
{
    private readonly List<EventLogEntry> _entries = [];

    public FakeEventLogReader Add(EventLogChannel channel, int eventId, string provider, DateTime timeUtc, EventLogLevel level = EventLogLevel.Error)
    {
        _entries.Add(new EventLogEntry(_entries.Count + 1, eventId, provider, timeUtc, level, channel));
        return this;
    }

    public IReadOnlyList<EventLogEntry> Query(EventLogQuery query) =>
        _entries
            .Where(e => e.Channel == query.Channel
                && query.EventIds.Contains(e.EventId)
                && e.TimeUtc >= query.SinceUtc
                && (query.Provider is null || string.Equals(e.Provider, query.Provider, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(e => e.TimeUtc)
            .Take(Math.Max(0, query.MaxResults))
            .ToList();
}

/// <summary><see cref="ISystemStatsReader"/> 페이크. 값을 직접 지정한다.</summary>
public sealed class FakeSystemStatsReader : ISystemStatsReader
{
    public DiskSpace Disk { get; set; } = new("C:", 100L << 30, 500L << 30);
    public MemoryStatus Memory { get; set; } = new(16L << 30, 8L << 30);
    public TimeSpan Uptime { get; set; } = TimeSpan.FromHours(5);

    public DiskSpace GetSystemDiskSpace() => Disk;
    public MemoryStatus GetMemoryStatus() => Memory;
    public TimeSpan GetUptime() => Uptime;
}
