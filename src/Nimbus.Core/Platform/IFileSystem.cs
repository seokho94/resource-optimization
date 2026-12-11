using Nimbus.Core.Paths;

namespace Nimbus.Core.Platform;

/// <summary>경로 접근 결과 상태. 재분석 지점과 허용 루트 밖 경로는 OS를 건드리기 전에(또는 건너뛰며) 거부한다.</summary>
public enum PathAccessStatus
{
    Ok,
    InvalidPath,
    OutsideAllowedRoot,
    ReparsePoint,
    NotFound,
    AccessDenied,
}

/// <summary>열거 항목. <see cref="Path"/>는 정규화된 전체 경로.</summary>
public sealed record FileSystemEntry(string Path, bool IsDirectory, long Size, DateTime LastWriteUtc, FileAttributes Attributes);

/// <summary>열거 결과. <see cref="SkippedReparsePoints"/>는 건너뛴 재분석 지점 수(따라가지 않음).</summary>
public sealed record DirectoryListing(PathAccessStatus Status, IReadOnlyList<FileSystemEntry> Entries, int SkippedReparsePoints)
{
    public static DirectoryListing Failed(PathAccessStatus status) => new(status, [], 0);
}

/// <summary>크기 합산 결과. 재분석 지점은 따라가지도 합산하지도 않는다.</summary>
public sealed record DirectorySize(PathAccessStatus Status, long Bytes, int FileCount, int SkippedReparsePoints)
{
    public static DirectorySize Failed(PathAccessStatus status) => new(status, 0, 0, 0);
}

/// <summary>
/// 허용 루트 안 파일 시스템 읽기 추상화. 모든 경로는 <see cref="AllowedPathGuard"/>(PathNormalizer + AllowedRootSet)를 거친다.
/// 재분석 지점(정션·심볼릭 링크)은 따라가지 않는다: 대상이 재분석 지점이거나 루트부터 그 사이에 있으면 거부하고,
/// 열거·합산 중 만나면 건너뛴다. 구현은 Nimbus.Platform.Windows.
/// </summary>
public interface IFileSystem
{
    /// <summary>디렉터리 항목을 열거한다. 정규화된 전체 경로 순서(대소문자 무시)로 돌려준다.</summary>
    DirectoryListing Enumerate(AllowedRootId root, string path, bool recursive, CancellationToken ct = default);

    /// <summary>디렉터리(또는 파일 하나)의 크기를 합산한다.</summary>
    DirectorySize GetSize(AllowedRootId root, string path, CancellationToken ct = default);
}
