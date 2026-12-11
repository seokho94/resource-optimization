using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Nimbus.Core.Paths;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Nimbus.Platform.Windows.Files;

public enum HandleDeleteOutcome
{
    Deleted,
    /// <summary>열기 전에 이미 없다.</summary>
    Gone,
    /// <summary>다른 프로세스가 사용 중이다(공유 위반·삭제 대기).</summary>
    Locked,
    AccessDenied,
    /// <summary>경로가 올바르지 않거나, 핸들로 확인한 최종 경로가 허용 루트 밖이다.</summary>
    OutsideAllowedRoot,
    /// <summary>대상이 재분석 지점(정션·심볼릭 링크 등)이다.</summary>
    ReparsePoint,
    /// <summary>링크 수가 2 이상인 하드 링크다.</summary>
    HardLink,
    /// <summary>폴더 등 일반 파일이 아니다.</summary>
    NotAFile,
    Failed,
}

public enum DeleteMode { Permanent, RecycleBin }

public readonly record struct HandleDeleteResult(HandleDeleteOutcome Outcome, int Win32Error = 0)
{
    public bool IsDeleted => Outcome == HandleDeleteOutcome.Deleted;
}

/// <summary>
/// 핸들 기반 파일 삭제 프리미티브(TOCTOU 대응). 경로 문자열로 지우지 않고 한 번 연 핸들로 모든 검사를 하고 같은 핸들로 지운다.
/// 절차: ① FILE_FLAG_OPEN_REPARSE_POINT로 열기 ② 핸들의 최종 경로가 허용 루트 안인지 확인 ③ 재분석 지점 거부
/// ④ 링크 수 2 이상 거부 ⑤ FileDispositionInfoEx로 삭제(옵션: 휴지통 이동).
/// 설계: docs/design/architecture.md, security-and-release.md의 TOCTOU 대응.
/// </summary>
public sealed unsafe class HandleFileDeleter
{
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int ErrorAccessDenied = 5;
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ErrorDeletePending = 303;

    private readonly AllowedRootSet _roots;

    public HandleFileDeleter(AllowedRootSet roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        _roots = roots;
    }

    /// <summary>허용 루트 <paramref name="rootId"/> 아래의 일반 파일 하나를 지운다.</summary>
    public HandleDeleteResult Delete(AllowedRootId rootId, string path, DeleteMode mode = DeleteMode.Permanent)
    {
        PathNormalizationResult requested = PathNormalizer.Normalize(path);
        if (!requested.IsValid)
            return new(HandleDeleteOutcome.OutsideAllowedRoot);

        using SafeFileHandle? handle = Open(requested.Path!, out int openError);
        if (handle is null)
            return new(MapOpenError(openError), openError);

        // 열린 핸들로 실제 위치를 다시 확인한다(중간 폴더의 정션·링크로 허용 루트 밖에 닿는 경우 포함).
        string? finalPath = FileHandleNative.GetFinalPath(handle);
        if (finalPath is null)
            return new(HandleDeleteOutcome.Failed, Marshal.GetLastWin32Error());

        PathNormalizationResult resolved = PathNormalizer.Normalize(finalPath);
        if (!resolved.IsValid || !_roots.IsWithin(rootId, resolved.Path!))
            return new(HandleDeleteOutcome.OutsideAllowedRoot);

        if (!FileHandleNative.TryGetInformation(handle, out BY_HANDLE_FILE_INFORMATION info))
            return new(HandleDeleteOutcome.Failed, Marshal.GetLastWin32Error());

        FILE_FLAGS_AND_ATTRIBUTES attributes = (FILE_FLAGS_AND_ATTRIBUTES)info.dwFileAttributes;
        if (attributes.HasFlag(FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_REPARSE_POINT))
            return new(HandleDeleteOutcome.ReparsePoint);
        if (attributes.HasFlag(FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_DIRECTORY))
            return new(HandleDeleteOutcome.NotAFile);
        if (info.nNumberOfLinks >= 2)
            return new(HandleDeleteOutcome.HardLink);

        if (mode == DeleteMode.Permanent)
            return FileHandleNative.MarkDelete(handle);

        // 휴지통 이동: 셸이 같은 파일을 열 수 있도록 검사용 핸들을 먼저 닫고, 검사한 최종 경로로 옮긴다.
        handle.Close();
        int hr = RecycleBinMover.Recycle(finalPath);
        return hr == 0 ? new(HandleDeleteOutcome.Deleted) : new(HandleDeleteOutcome.Failed, hr);
    }

    private static HandleDeleteOutcome MapOpenError(int error) => error switch
    {
        ErrorFileNotFound or ErrorPathNotFound => HandleDeleteOutcome.Gone,
        ErrorSharingViolation or ErrorLockViolation or ErrorDeletePending => HandleDeleteOutcome.Locked,
        ErrorAccessDenied => HandleDeleteOutcome.AccessDenied,
        _ => HandleDeleteOutcome.Failed,
    };

    private static SafeFileHandle? Open(string path, out int error)
    {
        HANDLE raw;
        fixed (char* p = path)
        {
            raw = PInvoke.CreateFile(
                new PCWSTR(p),
                (uint)(FILE_ACCESS_RIGHTS.DELETE | FILE_ACCESS_RIGHTS.FILE_READ_ATTRIBUTES),
                FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
                null, FILE_CREATION_DISPOSITION.OPEN_EXISTING,
                FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS,
                default);
        }

        if (raw == HANDLE.INVALID_HANDLE_VALUE)
        {
            error = Marshal.GetLastWin32Error();
            return null;
        }

        error = 0;
        return new SafeFileHandle(raw, ownsHandle: true);
    }
}
