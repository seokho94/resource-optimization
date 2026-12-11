using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Nimbus.Platform.Windows.Files;

/// <summary>파일 핸들 대상 Win32 호출 모음(최종 경로·파일 정보·삭제 처분).</summary>
internal static unsafe class FileHandleNative
{
    private const int ErrorAccessDenied = 5;
    private const int ErrorSharingViolation = 32;
    private const int ErrorInvalidParameter = 87;

    public static string? GetFinalPath(SafeFileHandle handle)
    {
        bool added = false;
        handle.DangerousAddRef(ref added);
        try
        {
            HANDLE h = new(handle.DangerousGetHandle());
            for (uint capacity = 512; capacity <= 65536; capacity *= 2)
            {
                char[] buffer = new char[capacity];
                fixed (char* p = buffer)
                {
                    uint length = PInvoke.GetFinalPathNameByHandle(h, new PWSTR(p), capacity,
                        GETFINALPATHNAMEBYHANDLE_FLAGS.FILE_NAME_NORMALIZED | GETFINALPATHNAMEBYHANDLE_FLAGS.VOLUME_NAME_DOS);
                    if (length == 0)
                        return null;
                    if (length < capacity)
                        return StripExtendedPrefix(new string(p, 0, (int)length));
                    capacity = Math.Max(capacity, length);
                }
            }

            return null;
        }
        finally
        {
            if (added)
                handle.DangerousRelease();
        }
    }

    public static bool TryGetInformation(SafeFileHandle handle, out BY_HANDLE_FILE_INFORMATION info)
    {
        bool added = false;
        handle.DangerousAddRef(ref added);
        try
        {
            fixed (BY_HANDLE_FILE_INFORMATION* p = &info)
            {
                return PInvoke.GetFileInformationByHandle(new HANDLE(handle.DangerousGetHandle()), p);
            }
        }
        finally
        {
            if (added)
                handle.DangerousRelease();
        }
    }

    /// <summary>FileDispositionInfoEx로 삭제한다(POSIX 의미론 우선, 미지원이면 일반 삭제).</summary>
    public static HandleDeleteResult MarkDelete(SafeFileHandle handle)
    {
        bool added = false;
        handle.DangerousAddRef(ref added);
        try
        {
            HANDLE h = new(handle.DangerousGetHandle());
            int error = SetDisposition(h,
                FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_POSIX_SEMANTICS);
            if (error == ErrorInvalidParameter)
                error = SetDisposition(h, FILE_DISPOSITION_INFO_EX_FLAGS.FILE_DISPOSITION_FLAG_DELETE);

            return error switch
            {
                0 => new HandleDeleteResult(HandleDeleteOutcome.Deleted),
                ErrorAccessDenied => new HandleDeleteResult(HandleDeleteOutcome.AccessDenied, error),
                ErrorSharingViolation => new HandleDeleteResult(HandleDeleteOutcome.Locked, error),
                _ => new HandleDeleteResult(HandleDeleteOutcome.Failed, error),
            };
        }
        finally
        {
            if (added)
                handle.DangerousRelease();
        }
    }

    private static int SetDisposition(HANDLE handle, FILE_DISPOSITION_INFO_EX_FLAGS flags)
    {
        FILE_DISPOSITION_INFO_EX info = new() { Flags = flags };
        return PInvoke.SetFileInformationByHandle(handle, FILE_INFO_BY_HANDLE_CLASS.FileDispositionInfoEx, &info, (uint)sizeof(FILE_DISPOSITION_INFO_EX))
            ? 0
            : Marshal.GetLastWin32Error();
    }

    private static string StripExtendedPrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            return @"\\" + path[8..];
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path[4..];
        return path;
    }
}
