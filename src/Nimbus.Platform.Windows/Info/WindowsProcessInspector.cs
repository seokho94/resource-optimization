using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace Nimbus.Platform.Windows.Info;

/// <summary>프로세스 이미지 경로·세션 ID·토큰 상승 여부 조회(ADR-001 3.2절 P-2·P-3·P-5·P-6).</summary>
public sealed unsafe class WindowsProcessInspector : IProcessInspector
{
    public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)
        ?? new ProcessInfo(Environment.ProcessId, null, null, null, null);

    public ProcessInfo? Query(int processId)
    {
        if (processId <= 0)
            return null;

        HANDLE process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (process.IsNull)
            return null;

        try
        {
            return new ProcessInfo(
                processId,
                GetImagePath(process),
                GetSessionId(processId),
                GetIsElevated(process),
                GetCreationTimeUtc(process));
        }
        finally
        {
            PInvoke.CloseHandle(process);
        }
    }

    private static string? GetImagePath(HANDLE process)
    {
        // 긴 경로를 고려해 버퍼를 늘려 가며 재시도한다.
        for (uint capacity = 1024; capacity <= 32768; capacity *= 2)
        {
            char[] buffer = new char[capacity];
            uint size = capacity;
            fixed (char* p = buffer)
            {
                if (PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, new PWSTR(p), &size))
                    return new string(p, 0, (int)size);
            }

            if (System.Runtime.InteropServices.Marshal.GetLastWin32Error() != (int)WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
                return null;
        }

        return null;
    }

    private static int? GetSessionId(int processId)
    {
        uint session;
        return PInvoke.ProcessIdToSessionId((uint)processId, &session) ? (int)session : null;
    }

    private static bool? GetIsElevated(HANDLE process)
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, &token))
            return null;

        try
        {
            TOKEN_ELEVATION elevation;
            uint returned;
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &elevation, (uint)sizeof(TOKEN_ELEVATION), &returned))
                return null;
            return elevation.TokenIsElevated != 0;
        }
        finally
        {
            PInvoke.CloseHandle(token);
        }
    }

    private static DateTime? GetCreationTimeUtc(HANDLE process)
    {
        using var safe = new Microsoft.Win32.SafeHandles.SafeProcessHandle((nint)process.Value, ownsHandle: false);
        if (!PInvoke.GetProcessTimes(safe, out System.Runtime.InteropServices.ComTypes.FILETIME creation, out _, out _, out _))
            return null;

        long fileTime = ((long)creation.dwHighDateTime << 32) | (uint)creation.dwLowDateTime;
        return DateTime.FromFileTimeUtc(fileTime);
    }
}
