using Nimbus.Core.Paths;
using Nimbus.Core.Platform;

namespace Nimbus.Platform.Windows.Files;

/// <summary>
/// <see cref="IFileSystem"/>의 Windows 구현. 모든 경로는 <see cref="AllowedPathGuard"/>를 먼저 거치고,
/// 허용 루트부터 대상까지의 각 단계가 재분석 지점이면 거부한다. 열거·합산 중 만난 재분석 지점은 따라가지 않고 건너뛴다.
/// </summary>
public sealed class WindowsFileSystem(AllowedRootSet roots) : IFileSystem
{
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = 0, // 재분석 지점·숨김·시스템 항목도 보이게 해서 직접 판정한다.
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
    };

    public DirectoryListing Enumerate(AllowedRootId root, string path, bool recursive, CancellationToken ct = default)
    {
        var (status, dir) = Resolve(root, path);
        if (status != PathAccessStatus.Ok)
            return DirectoryListing.Failed(status);
        if (!Directory.Exists(dir))
            return DirectoryListing.Failed(PathAccessStatus.NotFound);

        var entries = new List<FileSystemEntry>();
        var skipped = 0;
        if (!Walk(dir!, recursive, ct, entries.Add, ref skipped))
            return DirectoryListing.Failed(PathAccessStatus.AccessDenied);

        entries.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return new DirectoryListing(PathAccessStatus.Ok, entries, skipped);
    }

    public DirectorySize GetSize(AllowedRootId root, string path, CancellationToken ct = default)
    {
        var (status, target) = Resolve(root, path);
        if (status != PathAccessStatus.Ok)
            return DirectorySize.Failed(status);

        try
        {
            if (File.Exists(target))
                return new DirectorySize(PathAccessStatus.Ok, new FileInfo(target!).Length, 1, 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return DirectorySize.Failed(PathAccessStatus.AccessDenied);
        }

        if (!Directory.Exists(target))
            return DirectorySize.Failed(PathAccessStatus.NotFound);

        long bytes = 0;
        var count = 0;
        var skipped = 0;
        var ok = Walk(target!, true, ct, e =>
        {
            if (!e.IsDirectory)
            {
                bytes += e.Size;
                count++;
            }
        }, ref skipped);
        return ok
            ? new DirectorySize(PathAccessStatus.Ok, bytes, count, skipped)
            : DirectorySize.Failed(PathAccessStatus.AccessDenied);
    }

    private (PathAccessStatus Status, string? Path) Resolve(AllowedRootId root, string path)
    {
        var guard = AllowedPathGuard.Check(roots, root, path);
        if (guard.Status == PathGuardStatus.InvalidPath)
            return (PathAccessStatus.InvalidPath, null);
        if (guard.Status == PathGuardStatus.OutsideAllowedRoot)
            return (PathAccessStatus.OutsideAllowedRoot, null);

        // 루트부터 대상까지 하나라도 재분석 지점이면 거부한다(없는 경로는 NotFound).
        foreach (var step in AllowedPathGuard.ChainFromRoot(roots, root, guard.NormalizedPath!))
        {
            try
            {
                if ((File.GetAttributes(step) & FileAttributes.ReparsePoint) != 0)
                    return (PathAccessStatus.ReparsePoint, null);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                return (PathAccessStatus.NotFound, null);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return (PathAccessStatus.AccessDenied, null);
            }
        }

        return (PathAccessStatus.Ok, guard.NormalizedPath);
    }

    /// <summary>디렉터리를 순회한다. 열 수 없는 최상위 디렉터리면 false, 하위는 건너뛴다.</summary>
    private static bool Walk(string dir, bool recursive, CancellationToken ct, Action<FileSystemEntry> add, ref int skipped)
    {
        List<FileSystemInfo> items;
        try
        {
            items = new DirectoryInfo(dir).EnumerateFileSystemInfos("*", Options).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                skipped++;
                continue;
            }

            var isDir = (item.Attributes & FileAttributes.Directory) != 0;
            long size;
            try
            {
                size = isDir ? 0 : ((FileInfo)item).Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            add(new FileSystemEntry(item.FullName, isDir, size, item.LastWriteTimeUtc, item.Attributes));
            if (isDir && recursive)
                Walk(item.FullName, true, ct, add, ref skipped);
        }

        return true;
    }
}
