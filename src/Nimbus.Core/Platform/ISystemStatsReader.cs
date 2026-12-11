namespace Nimbus.Core.Platform;

/// <summary>볼륨 용량. <see cref="Volume"/>은 "C:" 형식.</summary>
public sealed record DiskSpace(string Volume, long FreeBytes, long TotalBytes);

/// <summary>물리 메모리 현황(바이트).</summary>
public sealed record MemoryStatus(long TotalBytes, long AvailableBytes);

/// <summary>F-16이 읽는 디스크 여유·메모리·업타임. 읽기 전용이며 관리자 권한이 필요 없다. 구현은 Nimbus.Platform.Windows.</summary>
public interface ISystemStatsReader
{
    /// <summary>Windows가 설치된 볼륨의 용량.</summary>
    DiskSpace GetSystemDiskSpace();

    MemoryStatus GetMemoryStatus();

    /// <summary>마지막 부팅 이후 경과 시간.</summary>
    TimeSpan GetUptime();
}
