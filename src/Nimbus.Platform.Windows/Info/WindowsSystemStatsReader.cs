using System.Runtime.InteropServices;
using Nimbus.Core.Platform;

namespace Nimbus.Platform.Windows.Info;

/// <summary>시스템 볼륨 용량(DriveInfo), 물리 메모리(GlobalMemoryStatusEx), 업타임(TickCount64)을 읽는다.</summary>
public sealed partial class WindowsSystemStatsReader : ISystemStatsReader
{
    public DiskSpace GetSystemDiskSpace()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        var drive = new DriveInfo(root);
        return new DiskSpace(root.TrimEnd('\\'), drive.AvailableFreeSpace, drive.TotalSize);
    }

    public MemoryStatus GetMemoryStatus()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            throw new InvalidOperationException("GlobalMemoryStatusEx 실패");
        return new MemoryStatus((long)status.TotalPhys, (long)status.AvailPhys);
    }

    public TimeSpan GetUptime() => TimeSpan.FromMilliseconds(Environment.TickCount64);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
