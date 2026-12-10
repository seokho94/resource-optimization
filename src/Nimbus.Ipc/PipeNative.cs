using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Nimbus.Ipc;

internal static partial class PipeNative
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    public static int GetClientProcessId(SafePipeHandle pipe) =>
        GetNamedPipeClientProcessId(pipe, out uint pid) ? (int)pid : throw new IOException("클라이언트 PID를 조회하지 못했습니다.", Marshal.GetLastPInvokeError());

    public static int GetServerProcessId(SafePipeHandle pipe) =>
        GetNamedPipeServerProcessId(pipe, out uint pid) ? (int)pid : throw new IOException("서버 PID를 조회하지 못했습니다.", Marshal.GetLastPInvokeError());
}
