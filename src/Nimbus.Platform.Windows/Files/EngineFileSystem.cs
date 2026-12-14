using System.Runtime.CompilerServices;
using Nimbus.Core.Paths;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Files;

/// <summary>
/// 엔진의 파일 읽기·쓰기 추상화(<see cref="IFileSystemReader"/>·<see cref="IFileSystemWriter"/>)를 허용 루트 기반 구현에 잇는다.
/// 열거는 <see cref="WindowsFileSystem"/>(재분석 지점은 따라가지 않고 건너뜀), 삭제는 <see cref="HandleFileDeleter"/>(핸들 기반, TOCTOU 대응)가 맡는다.
/// 경로 문자열 삭제 API는 없고, 허용 루트 ID와 루트 기준 상대 경로만 받는다(M-2).
/// </summary>
public sealed class EngineFileSystem(AllowedRootSet roots) : IFileSystemReader, IFileSystemWriter
{
    private readonly WindowsFileSystem _reader = new(roots);
    private readonly HandleFileDeleter _deleter = new(roots);

    public async IAsyncEnumerable<FileEntry> EnumerateAsync(string allowedRootId, [EnumeratorCancellation] CancellationToken ct)
    {
        if (!Enum.TryParse(allowedRootId, out AllowedRootId id))
            yield break;

        foreach (string rootPath in roots.GetRoots(id))
        {
            DirectoryListing listing = _reader.Enumerate(id, rootPath, recursive: true, ct);
            if (listing.Status != PathAccessStatus.Ok)
                continue;

            foreach (FileSystemEntry e in listing.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string relative = Path.GetRelativePath(rootPath, e.Path);
                // 하드 링크 수는 열거로 알 수 없다. 삭제 단계가 핸들로 링크 수를 다시 확인해 2 이상이면 거부한다.
                yield return new FileEntry(relative, e.Size, e.LastWriteUtc, e.Attributes, false, 1);
            }
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    public long GetVolumeFreeSpace(string volume) => new DriveInfo(volume).AvailableFreeSpace;

    public string? ResolveRootPath(string allowedRootId) =>
        Enum.TryParse(allowedRootId, out AllowedRootId id) ? roots.GetRoots(id).FirstOrDefault() : null;

    public long? GetFileSize(string fullPath)
    {
        try
        {
            var info = new FileInfo(fullPath);
            return info.Exists ? info.Length : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public DeleteResult DeleteUnderRoot(string allowedRootId, FileEntry entry, DateTime expectedLastWriteUtc)
    {
        if (!Enum.TryParse(allowedRootId, out AllowedRootId id))
            return DeleteResult.AccessDenied;

        foreach (string rootPath in roots.GetRoots(id))
        {
            string full;
            try
            {
                full = Path.GetFullPath(Path.Combine(rootPath, entry.RelativePath));
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return DeleteResult.AccessDenied;
            }

            DateTime lastWrite;
            try
            {
                if (!File.Exists(full))
                    continue;
                lastWrite = File.GetLastWriteTimeUtc(full);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return DeleteResult.AccessDenied;
            }

            // 열거 뒤에 내용이 바뀐 파일은 지우지 않는다.
            if (lastWrite != expectedLastWriteUtc)
                return DeleteResult.Changed;

            HandleDeleteResult result = _deleter.Delete(id, full);
            return result.Outcome switch
            {
                HandleDeleteOutcome.Deleted => DeleteResult.Deleted,
                HandleDeleteOutcome.Gone => DeleteResult.Gone,
                HandleDeleteOutcome.Locked => DeleteResult.Locked,
                HandleDeleteOutcome.AccessDenied => DeleteResult.AccessDenied,
                _ => DeleteResult.Changed,
            };
        }

        return DeleteResult.Gone;
    }
}
