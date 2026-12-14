// 설계 근거: modules.md 3.1.8절. 실행 전 검사: 전원 연결(GetSystemPowerStatus), 유휴 10분(GetLastInputInfo), 전체 화면 앱(SHQueryUserNotificationState).
using System.Runtime.InteropServices;

namespace Nimbus.Scheduled;

/// <summary>예약 실행 전에 지금 돌려도 되는지 판단한다. <see cref="SkipReason.None"/>이면 실행한다.</summary>
public interface IScheduleConditions
{
    SkipReason Check();
}

/// <summary>재부팅 대기 중인지(F-03 항목만 건너뛴다).</summary>
public interface IRebootPendingProbe
{
    bool IsRebootPending();
}

public static partial class WindowsScheduleConditions
{
    /// <summary>입력 없이 이만큼 지나야 유휴로 본다.</summary>
    public static readonly TimeSpan RequiredIdle = TimeSpan.FromMinutes(10);

    public static IScheduleConditions Create() => new Probe();

    private sealed class Probe : IScheduleConditions
    {
        public SkipReason Check()
        {
            if (!IsOnAcPower())
                return SkipReason.OnBattery;
            if (GetIdleTime() < RequiredIdle)
                return SkipReason.NotIdle;
            if (IsFullScreenOrBusy())
                return SkipReason.FullScreen;
            return SkipReason.None;
        }
    }

    // ACLineStatus: 0 = 배터리, 1 = 전원 연결, 255 = 알 수 없음(데스크톱 등). 알 수 없으면 막지 않는다.
    private static bool IsOnAcPower() => !GetSystemPowerStatus(out SystemPowerStatus s) || s.ACLineStatus != 0;

    private static TimeSpan GetIdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info))
            return TimeSpan.Zero; // 알 수 없으면 유휴가 아닌 것으로 본다(사용자 작업을 방해하지 않는 쪽).
        uint idleMs = unchecked((uint)Environment.TickCount - info.Time);
        return TimeSpan.FromMilliseconds(idleMs);
    }

    // QUNS_BUSY(2): 전체 화면 앱, QUNS_RUNNING_D3D_FULL_SCREEN(3): 전체 화면 게임, QUNS_PRESENTATION_MODE(4): 발표 모드.
    private static bool IsFullScreenOrBusy() =>
        SHQueryUserNotificationState(out int state) == 0 && state is 2 or 3 or 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetSystemPowerStatus")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SystemPowerStatus status);

    [LibraryImport("user32.dll", EntryPoint = "GetLastInputInfo")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInputInfo info);

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryUserNotificationState")]
    private static partial int SHQueryUserNotificationState(out int state);
}

/// <summary>재부팅 대기 표지(CBS·Windows Update·보류 중인 파일 이름 변경)를 레지스트리에서 읽는다.</summary>
public sealed class RegistryRebootPendingProbe : IRebootPendingProbe
{
    public bool IsRebootPending()
    {
        try
        {
            using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            return KeyExists(hklm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                || KeyExists(hklm, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")
                || HasPendingRename(hklm);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static bool KeyExists(Microsoft.Win32.RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key is not null;
    }

    private static bool HasPendingRename(Microsoft.Win32.RegistryKey root)
    {
        using var key = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
        return key?.GetValue("PendingFileRenameOperations") is not null;
    }
}
