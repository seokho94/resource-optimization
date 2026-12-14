// 설계 근거: modules.md 3.1.8절·NFR-P6. 프로세스를 BELOW_NORMAL로 낮추고 PROCESS_MODE_BACKGROUND_BEGIN(I/O Very Low)을 켠다.
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nimbus.Scheduled;

public static partial class ProcessThrottle
{
    private const uint ProcessModeBackgroundBegin = 0x00100000;

    /// <summary>
    /// 실패해도 정리는 계속한다(우선순위는 최선 노력). 배경 모드 시작 여부를 돌려준다.
    /// 배경 모드는 CPU를 더 낮추고 I/O 우선순위를 Very Low로 만든다.
    /// </summary>
    public static bool Apply()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            self.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
        }

        return SetPriorityClass(GetCurrentProcess(), ProcessModeBackgroundBegin);
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", EntryPoint = "SetPriorityClass")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetPriorityClass(nint process, uint priorityClass);
}
