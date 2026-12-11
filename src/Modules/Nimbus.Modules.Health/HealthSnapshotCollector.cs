// 설계 근거: docs/design/modules.md 3.7절(F-16 상태 요약, F-22 안정성 지표), feature-spec F-18(전후 비교).
// 읽기 전용이다. 디스크·메모리·업타임은 ISystemStatsReader, 시작 프로그램 수는 Run 키와 StartupApproved 값,
// 안정성 지표는 이벤트 로그(메시지 본문 없이 건수만)에서 모은다.
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using CoreEventLogReader = Nimbus.Core.Platform.IEventLogReader;

namespace Nimbus.Modules.Health;

public sealed class HealthSnapshotCollector(
    ISystemStatsReader stats,
    CoreEventLogReader eventLog,
    IRegistryReader registry,
    IClock clock)
{
    /// <summary>안정성 집계 기간(일).</summary>
    public const int DefaultStabilityWindowDays = 30;

    private const string View = "64";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    // (hive, Run 키, StartupApproved 하위 키). F-06이 다루는 위치와 같다.
    private static readonly (string Hive, string RunKey, string ApprovedKey)[] RunLocations =
    [
        ("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Run", Approved + @"\Run"),
        ("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", Approved + @"\Run"),
        ("HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Approved + @"\Run32"),
    ];

    public HealthSnapshot Collect(int stabilityWindowDays = DefaultStabilityWindowDays)
    {
        var now = clock.UtcNow;
        var disk = stats.GetSystemDiskSpace();
        var memory = stats.GetMemoryStatus();
        var since = now.UtcDateTime.AddDays(-stabilityWindowDays);

        return new HealthSnapshot
        {
            CapturedAt = now,
            SystemVolume = disk.Volume,
            DiskFreeBytes = disk.FreeBytes,
            DiskTotalBytes = disk.TotalBytes,
            MemoryTotalBytes = memory.TotalBytes,
            MemoryAvailableBytes = memory.AvailableBytes,
            StartupItemCount = CountEnabledStartupItems(),
            UptimeSeconds = (long)stats.GetUptime().TotalSeconds,
            StabilityWindowDays = stabilityWindowDays,
            UnexpectedShutdowns = Count(EventLogQueries.UnexpectedShutdown(since, 1000)),
            DiskErrors = Count(EventLogQueries.DiskErrors(since, 1000)),
            AppCrashes = Count(EventLogQueries.AppCrashes(since, 1000)),
        };
    }

    /// <summary>작업 관리자에서 '사용 안 함'으로 바뀐 항목은 세지 않는다.</summary>
    internal int CountEnabledStartupItems()
    {
        var count = 0;
        foreach (var (hive, runKey, approvedKey) in RunLocations)
        {
            foreach (var name in registry.GetValueNames(hive, View, runKey))
            {
                var approved = registry.GetValue(hive, View, approvedKey, name);
                var disabled = approved.Exists && approved.Bytes is { Length: > 0 } b && (b[0] & 1) == 1;
                if (!disabled) count++;
            }
        }

        return count;
    }

    /// <summary>읽지 못하면 null(0건과 구분). 이벤트 로그가 꺼져 있어도 로그를 켜지 않는다.</summary>
    private int? Count(EventLogQuery query)
    {
        try
        {
            return eventLog.Query(query).Count;
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
