using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Modules.Health;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>F-16 상태 요약·F-22 안정성 지표 수집과 F-18 전후 스냅숏 저장·차이 계산을 가짜 어댑터로 검증한다.</summary>
public class HealthModuleTests : IDisposable
{
    private const string RunUser = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private readonly ModuleTestEnvironment _env = new();
    private readonly FakeSystemStatsReader _stats = new();
    private readonly FakeEventLogReader _events = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-health-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private HealthSnapshotCollector Collector(IEventLogReader? log = null) =>
        new(_stats, log ?? _events, _env.Registry, _env.Clock);

    [Fact]
    public void Summary_values_are_computed_from_fakes()
    {
        _stats.Disk = new DiskSpace("C:", 40L << 30, 200L << 30);
        _stats.Memory = new MemoryStatus(16L << 30, 6L << 30);
        _stats.Uptime = TimeSpan.FromHours(30);
        _env.Registry.SetValue("HKCU", "64", RunUser, "A", "REG_SZ", [1]);
        _env.Registry.SetValue("HKCU", "64", RunUser, "B", "REG_SZ", [1]);
        _env.Registry.SetValue("HKLM", "64", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "C", "REG_SZ", [1]);
        // B는 작업 관리자에서 사용 안 함.
        _env.Registry.SetValue("HKCU", "64", ApprovedRun, "B", "REG_BINARY", [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);

        var s = Collector().Collect();

        Assert.Equal("C:", s.SystemVolume);
        Assert.Equal(40L << 30, s.DiskFreeBytes);
        Assert.Equal(200L << 30, s.DiskTotalBytes);
        Assert.Equal(6L << 30, s.MemoryAvailableBytes);
        Assert.Equal(16L << 30, s.MemoryTotalBytes);
        Assert.Equal(30 * 3600, s.UptimeSeconds);
        Assert.Equal(2, s.StartupItemCount); // A, C (B는 작업 관리자에서 사용 안 함)
        Assert.Equal(_env.Clock.UtcNow, s.CapturedAt);
    }

    [Fact]
    public void Stability_counts_only_events_inside_window()
    {
        var now = _env.Clock.UtcNow.UtcDateTime;
        _events
            .Add(EventLogChannel.System, 41, "Microsoft-Windows-Kernel-Power", now.AddDays(-2))
            .Add(EventLogChannel.System, 6008, "EventLog", now.AddDays(-3))
            .Add(EventLogChannel.System, 41, "Microsoft-Windows-Kernel-Power", now.AddDays(-90)) // 기간 밖
            .Add(EventLogChannel.System, 51, "disk", now.AddDays(-1))
            .Add(EventLogChannel.Application, 1000, "Application Error", now.AddDays(-1))
            .Add(EventLogChannel.Application, 1000, "Application Error", now.AddDays(-5))
            .Add(EventLogChannel.Application, 1000, "Other Provider", now.AddDays(-5));

        var s = Collector().Collect();

        Assert.Equal(30, s.StabilityWindowDays);
        Assert.Equal(2, s.UnexpectedShutdowns);
        Assert.Equal(1, s.DiskErrors);
        Assert.Equal(2, s.AppCrashes);
    }

    [Fact]
    public void Unreadable_event_log_gives_null_not_zero()
    {
        var s = Collector(new ThrowingEventLog()).Collect();

        Assert.Null(s.UnexpectedShutdowns);
        Assert.Null(s.DiskErrors);
        Assert.Null(s.AppCrashes);
        Assert.True(s.DiskFreeBytes > 0); // 다른 값은 유지
    }

    [Fact]
    public void Before_after_snapshots_are_saved_in_session_and_diff_is_computed()
    {
        var now = _env.Clock.UtcNow.UtcDateTime;
        _env.Registry.SetValue("HKCU", "64", RunUser, "A", "REG_SZ", [1]);
        _env.Registry.SetValue("HKCU", "64", RunUser, "B", "REG_SZ", [1]);
        _events.Add(EventLogChannel.Application, 1000, "Application Error", now.AddDays(-1));
        _stats.Disk = new DiskSpace("C:", 40L << 30, 200L << 30);
        _stats.Memory = new MemoryStatus(16L << 30, 6L << 30);
        var before = Collector().Collect();

        // 적용: B 사용 안 함 + 정리로 2GB 확보 + 시간 경과.
        _env.Registry.SetValue("HKCU", "64", ApprovedRun, "B", "REG_BINARY", [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        _stats.Disk = new DiskSpace("C:", 42L << 30, 200L << 30);
        _stats.Memory = new MemoryStatus(16L << 30, 7L << 30);
        _env.Clock.Advance(TimeSpan.FromMinutes(2));
        var after = Collector().Collect();

        var store = new HistoryStore(_root);
        var session = new SessionRecord
        {
            SchemaVersion = HistorySchema.CurrentVersion,
            SessionId = "01JF3K8Z7Q9V2N4X6B8C0D1E2F",
            Scope = SessionScope.User,
            Trigger = SessionTrigger.Manual,
            Kind = SessionKind.Apply,
            StartedAt = before.CapturedAt,
            EndedAt = after.CapturedAt,
            AppVersion = "1.0.0",
            OsBuild = "26200.1",
            Health = new HealthSnapshotPair { Before = before, After = after },
            Items = [],
        };
        store.SaveSession(session);

        var loaded = store.ReadSession(store.SessionPath(session));
        Assert.Equal(before, loaded.Health!.Before);
        Assert.Equal(after, loaded.Health.After);

        var diff = HealthSnapshotDiff.Compare(loaded.Health)!;
        Assert.Equal(2L << 30, diff.DiskFreeBytesDelta);
        Assert.Equal(1L << 30, diff.MemoryAvailableBytesDelta);
        Assert.Equal(-1, diff.StartupItemCountDelta);
        Assert.Equal(0, diff.AppCrashesDelta);
        Assert.Equal(TimeSpan.FromMinutes(2), diff.Elapsed);
    }

    [Fact]
    public void Diff_keeps_negative_values_and_null_when_either_side_unknown()
    {
        var before = Snap(free: 50, crashes: 1);
        var after = Snap(free: 40, crashes: null);

        var diff = HealthSnapshotDiff.Compare(before, after);

        Assert.Equal(-10, diff.DiskFreeBytesDelta); // 나빠졌으면 그대로 보여 준다
        Assert.Null(diff.AppCrashesDelta);
        Assert.Null(HealthSnapshotDiff.Compare(new HealthSnapshotPair { Before = before }));
    }

    private HealthSnapshot Snap(long free, int? crashes) => new()
    {
        CapturedAt = _env.Clock.UtcNow,
        SystemVolume = "C:",
        DiskFreeBytes = free,
        DiskTotalBytes = 100,
        MemoryTotalBytes = 100,
        MemoryAvailableBytes = 50,
        StartupItemCount = 3,
        UptimeSeconds = 10,
        StabilityWindowDays = 30,
        UnexpectedShutdowns = 0,
        DiskErrors = 0,
        AppCrashes = crashes,
    };

    private sealed class ThrowingEventLog : IEventLogReader
    {
        public IReadOnlyList<EventLogEntry> Query(EventLogQuery query) => throw new InvalidOperationException("injected");
    }
}
