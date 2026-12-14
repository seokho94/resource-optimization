using System.Collections.Immutable;

namespace Nimbus.Modules.LargeFiles;

/// <summary>상위 목록 형식 7그룹(modules.md 3.6.2).</summary>
public enum FileTypeGroup { Video, Audio, Image, Archive, DiskImage, Document, Other }

public sealed record LargeFileInfo(string FullPath, long Size, DateTime LastWriteUtc, FileTypeGroup Group, bool CloudOnly);

/// <summary>폴더 크기 트리 한 노드(트리맵·표 보기 공용). 크기는 로컬 용량이라 온라인 전용 파일은 빠진다.</summary>
public sealed record FolderNode(string Name, string Path, long LocalBytes, long FileCount, ImmutableArray<FolderNode> Children);

/// <summary>시스템 폴더 묶음. 크기만 집계한다.</summary>
public sealed record SystemFolderGroup(long LocalBytes, long FileCount);

public sealed record LargeFileScanOptions
{
    public const long DefaultMinBytes = 500L * 1024 * 1024;
    public const int DefaultTopCount = 100;

    /// <summary>null이면 기본 루트(사용자 프로필).</summary>
    public string? Root { get; init; }

    public long MinBytes { get; init; } = DefaultMinBytes;
    public int TopCount { get; init; } = DefaultTopCount;
    public TimeSpan PartialInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>부분 결과의 폴더 트리 깊이(루트가 0). 최종 결과는 제한이 없다.</summary>
    public int PartialTreeDepth { get; init; } = 3;
}

/// <summary>스캔 결과(부분 포함). 메모리에만 두고 디스크에 쓰지 않는다(A-5.5).</summary>
public sealed record LargeFileSnapshot(
    string Root,
    FolderNode Tree,
    IReadOnlyList<LargeFileInfo> TopFiles,
    SystemFolderGroup SystemFolders,
    long TotalLocalBytes,
    long TotalFiles,
    long CloudOnlyFiles,
    long CloudOnlyBytes,
    int SkippedAccessDenied,
    int SkippedReparsePoints,
    bool IsFinal,
    bool Cancelled,
    int FoldersScanned = 0);
