using System.Runtime.InteropServices;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Info;

/// <summary>GetSystemPowerStatus로 AC 연결 여부를 읽는다. 배터리 전원일 때만 true.</summary>
public sealed partial class WindowsPowerStatus : IPowerStatus
{
    private const byte AcOffline = 0;
    private const byte NoSystemBattery = 128;

    public bool? IsOnBattery()
    {
        if (!GetSystemPowerStatus(out var status))
        {
            return null;
        }

        // 배터리가 없는 PC(데스크톱)는 AC 상태가 255로 오거나 배터리 플래그가 128이다.
        if ((status.BatteryFlag & NoSystemBattery) != 0)
        {
            return false;
        }

        return status.AcLineStatus switch
        {
            AcOffline => true,
            1 => false,
            _ => null,
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetSystemPowerStatus", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out SystemPowerStatus status);
}
