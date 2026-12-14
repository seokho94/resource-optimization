namespace Nimbus.Core.Platform;

/// <summary>폴더 하나의 항목. 크기는 논리 크기(nFileSizeHigh/Low)다.</summary>
public readonly record struct LargeFileDirEntry(string Name, bool IsDirectory, long Size, DateTime LastWriteUtc, FileAttributes Attributes);

/// <param name="Entries">읽은 항목. 접근이 거부된 폴더는 비어 있다.</param>
/// <param name="AccessDenied">폴더를 열지 못했다(건너뛰고 개수만 센다).</param>
public sealed record LargeFileDirListing(IReadOnlyList<LargeFileDirEntry> Entries, bool AccessDenied = false);

public enum VolumeKind { Fixed, Removable, Network, Other }

/// <param name="NukeOnDelete">볼륨 휴지통이 꺼져 있다(BitBucket\Volume\{GUID}\NukeOnDelete = 1).</param>
public readonly record struct VolumeTrashInfo(VolumeKind Kind, bool NukeOnDelete)
{
    /// <summary>고정 드라이브이고 휴지통이 꺼져 있지 않을 때만 휴지통으로 옮길 수 있다.</summary>
    public bool CanRecycle => Kind == VolumeKind.Fixed && !NukeOnDelete;
}

/// <summary>
/// 대용량 파일 탐색(modules.md 3.6절 F-14)용 읽기 전용 파일 시스템. 폴더 하나씩 읽고, 쓰기·삭제 메서드는 없다.
/// 구현은 FindFirstFileExW(FindExInfoBasic, LARGE_FETCH)로 열거한다.
/// </summary>
public interface ILargeFileSystem
{
    /// <summary>기본 탐색 루트(사용자 프로필).</summary>
    string DefaultRoot { get; }

    /// <summary>%WINDIR%·Program Files·ProgramData 등. 크기만 집계하고 개별 파일은 목록에 올리지 않는다.</summary>
    IReadOnlyList<string> SystemFolders { get; }

    /// <summary>폴더의 바로 아래 항목을 읽는다. 재분석 지점도 표시와 함께 돌려주며 따라가는 일은 호출자가 하지 않는다.</summary>
    LargeFileDirListing ListDirectory(string path);

    /// <summary>파일의 지금 크기·수정 시각. 없으면 null.</summary>
    LargeFileDirEntry? Probe(string fullPath);

    VolumeTrashInfo GetVolume(string fullPath);
}

/// <param name="HResult">0이면 성공.</param>
/// <param name="RecycledPath">휴지통 항목의 경로(PostDeleteItem의 psiNewlyCreated). 옮기지 못했으면 null.</param>
/// <param name="AbortedPermanentDelete">영구 삭제가 될 상황이라 PreDeleteItem에서 취소했다.</param>
public sealed record RecycleResult(int HResult, string? RecycledPath, bool AbortedPermanentDelete = false)
{
    public bool Succeeded => HResult == 0 && RecycledPath is not null;
}

/// <summary>휴지통 이동 전용. 영구 삭제 메서드는 없다.</summary>
public interface IRecycleBin
{
    RecycleResult MoveToRecycleBin(string fullPath);
}

public sealed class UnsupportedLargeFileSystem : ILargeFileSystem
{
    public static readonly UnsupportedLargeFileSystem Instance = new();

    private static NotSupportedException Unsupported() => new("대용량 파일 탐색이 연결되지 않았습니다.");

    public string DefaultRoot => throw Unsupported();

    public IReadOnlyList<string> SystemFolders => throw Unsupported();

    public LargeFileDirListing ListDirectory(string path) => throw Unsupported();

    public LargeFileDirEntry? Probe(string fullPath) => throw Unsupported();

    public VolumeTrashInfo GetVolume(string fullPath) => throw Unsupported();
}

public sealed class UnsupportedRecycleBin : IRecycleBin
{
    public static readonly UnsupportedRecycleBin Instance = new();

    public RecycleResult MoveToRecycleBin(string fullPath) => throw new NotSupportedException("휴지통 이동이 연결되지 않았습니다.");
}
