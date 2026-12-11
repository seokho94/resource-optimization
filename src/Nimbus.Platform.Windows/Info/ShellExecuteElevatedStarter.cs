using System.Runtime.InteropServices;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// ShellExecuteEx <c>runas</c>로 상승 실행하고 반환된 프로세스 핸들에서 PID를 얻는다.
/// SHELLEXECUTEINFOW는 CPU 아키텍처에 따라 CsWin32가 생성하지 않으므로(AnyCPU) 필요한 필드만 직접 선언한다.
/// </summary>
public sealed unsafe partial class ShellExecuteElevatedStarter : IElevatedProcessStarter
{
    private const int ErrorCancelled = 1223;
    private const uint SeeMaskNoCloseProcess = 0x00000040;
    private const int SwShowNormal = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct ShellExecuteInfo
    {
        public uint cbSize;
        public uint fMask;
        public nint hwnd;
        public char* lpVerb;
        public char* lpFile;
        public char* lpParameters;
        public char* lpDirectory;
        public int nShow;
        public nint hInstApp;
        public nint lpIDList;
        public char* lpClass;
        public nint hkeyClass;
        public uint dwHotKey;
        public nint hIconOrMonitor;
        public nint hProcess;
    }

    [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteExW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShellExecuteEx(ref ShellExecuteInfo info);

    public ElevatedStartResult Start(string executablePath, string arguments)
    {
        fixed (char* verb = "runas")
        fixed (char* file = executablePath)
        fixed (char* parameters = arguments)
        fixed (char* directory = Path.GetDirectoryName(executablePath))
        {
            var info = new ShellExecuteInfo
            {
                cbSize = (uint)sizeof(ShellExecuteInfo),
                fMask = SeeMaskNoCloseProcess,
                lpVerb = verb,
                lpFile = file,
                lpParameters = parameters,
                lpDirectory = directory,
                nShow = SwShowNormal,
            };

            if (!ShellExecuteEx(ref info))
            {
                int error = Marshal.GetLastWin32Error();
                return new ElevatedStartResult(error == ErrorCancelled ? ElevatedStartStatus.Cancelled : ElevatedStartStatus.Failed, 0, error);
            }

            if (info.hProcess == 0)
                return new ElevatedStartResult(ElevatedStartStatus.Failed, 0, 0);

            var process = new HANDLE((void*)info.hProcess);
            try
            {
                uint pid = PInvoke.GetProcessId(process);
                return pid == 0
                    ? new ElevatedStartResult(ElevatedStartStatus.Failed, 0, Marshal.GetLastWin32Error())
                    : new ElevatedStartResult(ElevatedStartStatus.Started, (int)pid, 0);
            }
            finally
            {
                PInvoke.CloseHandle(process);
            }
        }
    }
}
