using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Scheduled;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Scheduled.Tests;

/// <summary>F-19 예약 정리기: 대상 선별·실행 전 조건·이력·시간 제한·상태 파일.</summary>
public sealed class ScheduledCleanerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-sched-" + Guid.NewGuid().ToString("N"));

    public ScheduledCleanerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // ---- 도우미 ----

    private sealed class Conditions(SkipReason reason) : IScheduleConditions
    {
        public SkipReason Reason { get; set; } = reason;
        public SkipReason Check() => Reason;
    }

    private sealed class Reboot(bool pending) : IRebootPendingProbe
    {
        public bool IsRebootPending() => pending;
    }

    /// <summary>스캔 항목을 마음대로 정하는 모듈. 계획에 들어온 항목 ID와 적용한 항목 ID를 기록한다.</summary>
    private sealed class FakeModule(string id, IReadOnlyList<ScanItem> items, Func<CancellationToken, Task>? onScan = null) : IOptimizationModule
    {
        public List<string> Planned { get; } = [];
        public List<string> Applied { get; } = [];
        public bool Scanned { get; private set; }

        public ModuleDescriptor Descriptor { get; } = new(
            id, "cleanup.fake." + id, ModuleCategory.Cleanup, ScopeSupport.Both, ElevationRequirement.Partial, RiskLevel.Low, RollbackKind.None,
            HostKind.Ui | HostKind.Scheduled, true, false, TimeSpan.FromSeconds(60), 110);

        public async Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
        {
            Scanned = true;
            if (onScan is not null)
                await onScan(ct);
            return new ScanResult(1, id, ctx.Clock.UtcNow, "x", null, ScanStatus.Completed, items, new ScanCoverage(0, false, null), []);
        }

        public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
        {
            Assert.Equal(SelectionSource.Scheduled, selection.Source);
            var changes = new List<PlannedChange>();
            foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
            {
                Planned.Add(item.TargetId);
                changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", id, "DeleteFiles", item.Target, item.Current, item.Proposed,
                    item.Scope, item.Risk, RollbackKind.None, PolicyDecision.Allowed, item.Fingerprint, new Dictionary<string, string>()));
            }

            return ValueTask.FromResult(new ChangeSet("cs", id, changes, [], "hash-" + string.Join(',', Planned), false,
                RestorePointRequirement.None, 0, null));
        }

        public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => Task.FromResult<TargetState?>(null);

        public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new BackupRecord(new TargetState { FileCount = 2, TotalBytes = 1000 }, [], ctx.Clock.UtcNow, "sha"));

        public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
        {
            Applied.Add(change.Target.ValueName!);
            return Task.FromResult(new ApplyOutcome(true, new TargetState { FileCount = 0, TotalBytes = 0 }, 1000, 2, 0, 0, false, null));
        }

        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, null, null));

        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new RollbackOutcome(RollbackStatus.NotRollbackable, null, null));
    }

    private static ScanItem Item(string id, RiskLevel risk = RiskLevel.Low, bool schedulable = true, ChangeScope scope = ChangeScope.User,
        bool defaultSelected = true) =>
        new(id, new TargetRef { Type = TargetType.FileSet, Key = "UserTemp", ValueName = id }, new ResourceKey("k." + id), id, null, scope, risk,
            RollbackKind.None, defaultSelected, new TargetState { FileCount = 2, TotalBytes = 1000 }, new TargetState { FileCount = 0, TotalBytes = 0 },
            1000, 2, [], "fp-" + id, new Dictionary<string, string> { ["schedulable"] = schedulable ? "true" : "false" });

    private sealed class Gate(bool readable = true, string[]? modules = null, string[]? rules = null) : Nimbus.Core.Safety.ISafetyGate
    {
        public bool IsReadable { get; set; } = readable;
        public List<string> DisabledModules { get; } = [.. modules ?? []];
        public bool IsModuleDisabled(string moduleId) => DisabledModules.Contains(moduleId);
        public bool IsRuleRevoked(string ruleId) => (rules ?? []).Contains(ruleId);
        public void Refresh() { }
    }

    private sealed class Rig
    {
        public required ScheduledCleaner Cleaner { get; init; }
        public required HistoryStore Store { get; init; }
        public required SchedulerStateStore State { get; init; }
        public required Conditions Conditions { get; init; }
        public required ModuleTestEnvironment Env { get; init; }
    }

    private Rig Build(IEnumerable<IOptimizationModule> modules, SkipReason reason = SkipReason.None, bool rebootPending = false,
        ScheduledRunOptions? options = null, ModuleTestEnvironment? env = null, Func<HealthSnapshot?>? health = null, bool integrityOk = true, IToastNotifier? toast = null, Nimbus.Core.Safety.ISafetyGate? safety = null)
    {
        env ??= new ModuleTestEnvironment();
        env.Host = HostKind.Scheduled;
        var registry = ModuleRegistry.Create(HostKind.Scheduled, modules.Select(m => new ModuleRegistration(m.Descriptor, () => m)));
        var store = new HistoryStore(Path.Combine(_dir, "history"));
        var state = new SchedulerStateStore(Path.Combine(_dir, "scheduler-state.json"));
        var conditions = new Conditions(reason);
        var sessions = new ModuleSessionService(store, SessionScope.User, _ => env.CreateMutationContext());
        var cleaner = new ScheduledCleaner(registry, env.CreateScanContext, env.CreatePreviewContext(), sessions, null, store, state, conditions,
            new Reboot(rebootPending), health ?? (() => null), () => integrityOk, env.Clock, options, toast, safety);
        return new Rig { Cleaner = cleaner, Store = store, State = state, Conditions = conditions, Env = env };
    }

    private static HealthSnapshot Snapshot(long free) => new()
    {
        CapturedAt = FixedClock.DefaultNow,
        SystemVolume = "C:",
        DiskFreeBytes = free,
        DiskTotalBytes = 1_000_000,
        MemoryTotalBytes = 1,
        MemoryAvailableBytes = 1,
        StartupItemCount = 1,
        UptimeSeconds = 1,
        StabilityWindowDays = 30,
    };

    private static SchedulerSettings Settings(params string[] items) => new() { Items = items };

    private sealed class CountingToast : IToastNotifier
    {
        public List<(string Title, string Message)> Shown { get; } = [];
        public void Show(string title, string message) => Shown.Add((title, message));
    }

    // ---- 토스트 ----

    [Fact]
    public async Task A_completed_run_sends_exactly_one_toast_even_with_several_modules()
    {
        var toast = new CountingToast();
        var rig = Build([new FakeModule("F-02", [Item("a")]), new FakeModule("F-04", [Item("b")])], toast: toast);

        var result = await rig.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Completed, result.Outcome);
        Assert.Single(toast.Shown);
    }

    [Fact]
    public async Task Skipped_and_integrity_failed_runs_send_no_toast()
    {
        var toast = new CountingToast();
        var skipped = Build([new FakeModule("F-02", [Item("a")])], SkipReason.OnBattery, toast: toast);
        await skipped.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);
        var failed = Build([new FakeModule("F-02", [Item("a")])], integrityOk: false, toast: toast);
        await failed.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Empty(toast.Shown);
    }

    [Fact]
    public async Task A_throwing_toast_does_not_change_the_run_outcome()
    {
        var rig = Build([new FakeModule("F-02", [Item("a")])], toast: new ThrowingToast());

        var result = await rig.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Completed, result.Outcome);
    }

    private sealed class ThrowingToast : IToastNotifier
    {
        public void Show(string title, string message) => throw new InvalidOperationException("toast");
    }

    // ---- 대상 선별 ----

    [Fact]
    public async Task Medium_risk_and_non_schedulable_items_listed_in_settings_are_never_executed()
    {
        var module = new FakeModule("F-02",
        [
            Item("low-ok"),
            Item("medium", risk: RiskLevel.Medium),
            Item("rule-off", schedulable: false),
            Item("machine", scope: ChangeScope.Machine),
        ]);
        var rig = Build([module]);

        var result = await rig.Cleaner.RunAsync(Settings("low-ok", "medium", "rule-off", "machine"), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Completed, result.Outcome);
        Assert.Equal(["low-ok"], module.Planned);
        Assert.Equal(["low-ok"], module.Applied);
    }

    [Fact]
    public async Task Machine_scope_items_are_only_planned_when_run_elevated_and_never_without_a_machine_session_service()
    {
        var module = new FakeModule("F-02", [Item("machine", scope: ChangeScope.Machine)]);
        var elevated = Build([module], options: new ScheduledRunOptions { IsElevated = true });

        await elevated.Cleaner.RunAsync(Settings("machine"), TestContext.Current.CancellationToken);

        Assert.Equal(["machine"], module.Planned); // 상승 실행이면 계획에는 들어간다.
        Assert.Empty(module.Applied); // 시스템 범위 세션 서비스가 없으면 적용하지 않는다.
    }

    [Fact]
    public async Task Without_item_list_only_default_selected_eligible_items_run()
    {
        var module = new FakeModule("F-02", [Item("a"), Item("b", defaultSelected: false), Item("c", risk: RiskLevel.Medium)]);
        var rig = Build([module]);

        await rig.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Equal(["a"], module.Applied);
    }

    [Fact]
    public void Scheduled_registry_holds_only_cleanup_modules_and_never_setting_change_modules()
    {
        var scheduled = ScheduledCleaner.CreateRegistry();

        Assert.NotEmpty(scheduled.Modules);
        Assert.All(scheduled.Modules, m =>
        {
            Assert.True(m.Descriptor.Schedulable);
            Assert.Equal(ModuleCategory.Cleanup, m.Descriptor.Category);
            Assert.Equal(RiskLevel.Low, m.Descriptor.MaxRisk);
        });
        Assert.DoesNotContain(scheduled.Modules, m => m.Descriptor.Id is "F-06" or "F-07");

        // 시작 프로그램·프라이버시 카탈로그를 Scheduled 레지스트리에 직접 넣어도 하나도 등록되지 않는다.
        var settingModules = ModuleRegistry.Create(HostKind.Scheduled,
            Nimbus.Engine.Generated.Nimbus_Modules_StartupModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_PrivacyModuleCatalog.Registrations);
        Assert.Empty(settingModules.Modules);
    }

    [Fact]
    public async Task Reboot_pending_skips_only_the_update_cache_module()
    {
        var f02 = new FakeModule("F-02", [Item("a")]);
        var f03 = new FakeModule("F-03", [Item("b")]);
        var rig = Build([f02, f03], rebootPending: true);

        await rig.Cleaner.RunAsync(Settings("a", "b"), TestContext.Current.CancellationToken);

        Assert.True(f02.Scanned);
        Assert.False(f03.Scanned);
        Assert.Equal(["a"], f02.Applied);
    }

    // ---- 실행 전 조건 ----

    [Theory]
    [InlineData(SkipReason.OnBattery)]
    [InlineData(SkipReason.NotIdle)]
    [InlineData(SkipReason.FullScreen)]
    public async Task Unmet_conditions_skip_the_run_and_count_consecutive_skips(SkipReason reason)
    {
        var module = new FakeModule("F-02", [Item("a")]);
        var rig = Build([module], reason);

        var first = await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);
        var second = await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Skipped, first.Outcome);
        Assert.Equal(reason, second.SkipReason);
        Assert.False(module.Scanned);
        Assert.Empty(rig.Store.ListSessionFiles());
        var state = rig.State.Load();
        Assert.Equal(2, state.ConsecutiveSkips);
        Assert.Equal(reason, state.LastSkipReason);
        Assert.Equal(ScheduledOutcome.Skipped, state.LastOutcome);
    }

    [Fact]
    public async Task A_completed_run_resets_the_consecutive_skip_count()
    {
        var rig = Build([new FakeModule("F-02", [Item("a")])], SkipReason.NotIdle);
        await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);
        await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);

        rig.Conditions.Reason = SkipReason.None;
        await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);

        var state = rig.State.Load();
        Assert.Equal(0, state.ConsecutiveSkips);
        Assert.Equal(ScheduledOutcome.Completed, state.LastOutcome);
    }

    [Fact]
    public async Task Failed_integrity_check_runs_nothing_and_counts_the_failure()
    {
        var module = new FakeModule("F-02", [Item("a")]);
        var rig = Build([module], integrityOk: false);

        var result = await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.IntegrityFailed, result.Outcome);
        Assert.False(module.Scanned);
        Assert.Equal(1, rig.State.Load().IntegrityFailures);
        Assert.Empty(rig.Store.ListSessionFiles());
    }

    // ---- 이력 ----

    [Fact]
    public async Task Run_is_saved_as_a_scheduled_session_with_freed_bytes_and_health_snapshots()
    {
        int calls = 0;
        var module = new FakeModule("F-02", [Item("a"), Item("b")]);
        var rig = Build([module], health: () => Snapshot(calls++ == 0 ? 5_000 : 7_000));

        var result = await rig.Cleaner.RunAsync(Settings("a", "b"), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Completed, result.Outcome);
        Assert.Equal(2000, result.FreedBytes);
        var session = rig.Store.ReadSession(Assert.Single(rig.Store.ListSessionFiles()));
        Assert.Equal(SessionTrigger.Scheduled, session.Trigger);
        Assert.Equal(SessionKind.Apply, session.Kind);
        Assert.Equal(2, session.Result!.Succeeded);
        Assert.Equal(5_000, session.Health!.Before!.DiskFreeBytes);
        Assert.Equal(7_000, session.Health.After!.DiskFreeBytes);
        Assert.Equal(new FreeSpaceInfo { Volume = "C:", BeforeBytes = 5_000, AfterBytes = 7_000 }, session.FreeSpace);

        var state = rig.State.Load();
        Assert.Equal(2000, state.LastFreedBytes);
        Assert.Equal(session.SessionId, state.LastSessionId);
        Assert.Equal(ScheduledOutcome.Completed, state.LastOutcome);
    }

    [Fact]
    public async Task Real_temp_cleanup_module_deletes_old_files_through_the_scheduled_host()
    {
        var env = new ModuleTestEnvironment();
        var old = FixedClock.DefaultNow.UtcDateTime.AddDays(-30);
        env.Files.AddFile("UserTemp", "a.tmp", 100, old).AddFile("UserTemp", "sub\\b.tmp", 200, old);
        env.Host = HostKind.Scheduled;
        var registry = ScheduledCleaner.CreateRegistry();
        var store = new HistoryStore(Path.Combine(_dir, "history"));
        var state = new SchedulerStateStore(Path.Combine(_dir, "scheduler-state.json"));
        var cleaner = new ScheduledCleaner(registry, env.CreateScanContext, env.CreatePreviewContext(),
            new ModuleSessionService(store, SessionScope.User, _ => env.CreateMutationContext()), null, store, state,
            new Conditions(SkipReason.None), new Reboot(false), () => null, () => true, env.Clock);

        var result = await cleaner.RunAsync(new SchedulerSettings { Modules = ["F-02"] }, TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Completed, result.Outcome);
        Assert.Equal(300, result.FreedBytes);
        Assert.Equal(2, env.Files.WriteLog.Count);
        var session = store.ReadSession(Assert.Single(store.ListSessionFiles()));
        Assert.Equal(SessionTrigger.Scheduled, session.Trigger);
        Assert.Equal("F-02", Assert.Single(session.Items).ModuleId);
    }

    // ---- 30분 제한 ----

    [Fact]
    public async Task Exceeding_the_time_limit_stops_the_run_and_records_a_timeout()
    {
        var slow = new FakeModule("F-02", [Item("a")], ct => Task.Delay(Timeout.Infinite, ct));
        var rig = Build([slow], options: new ScheduledRunOptions { TimeLimit = TimeSpan.FromMilliseconds(150) });

        var result = await rig.Cleaner.RunAsync(Settings("a"), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.TimedOut, result.Outcome);
        Assert.Empty(slow.Applied);
        var state = rig.State.Load();
        Assert.Equal(ScheduledOutcome.TimedOut, state.LastOutcome);
        Assert.Equal(0, state.ConsecutiveSkips);
        var session = rig.Store.ReadSession(Assert.Single(rig.Store.ListSessionFiles()));
        Assert.Equal(SessionTrigger.Scheduled, session.Trigger);
    }

    [Fact]
    public void Default_time_limit_is_thirty_minutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), new ScheduledRunOptions().TimeLimit);
    }

    // ---- 상태·설정 파일 ----

    [Fact]
    public void State_file_round_trips_and_a_corrupt_file_starts_clean()
    {
        var store = new SchedulerStateStore(Path.Combine(_dir, "sub", "scheduler-state.json"));
        var state = new SchedulerState
        {
            LastRunAt = FixedClock.DefaultNow, LastOutcome = ScheduledOutcome.TimedOut, LastFreedBytes = 42, ConsecutiveSkips = 3,
            LastSkipReason = SkipReason.FullScreen, IntegrityFailures = 1, LastSessionId = "s",
        };
        store.Save(state);
        Assert.Equal(state, store.Load());
        Assert.Contains("\"timedOut\"", File.ReadAllText(store.Path), StringComparison.OrdinalIgnoreCase);

        File.WriteAllText(store.Path, "{ not json");
        Assert.Equal(new SchedulerState(), store.Load());
    }

    [Fact]
    public void Settings_file_reads_the_item_list()
    {
        string path = Path.Combine(_dir, "scheduler.json");
        File.WriteAllText(path, """{ "enabled": true, "items": ["temp.user"] }""");
        Assert.Equal(["temp.user"], SchedulerSettings.Load(path).Items);
    }

    [Fact]
    public void Windows_probes_run_without_throwing()
    {
        // 실제 값은 장비마다 다르다. P/Invoke 서명이 맞아 호출이 끝까지 가는지만 확인한다.
        _ = WindowsScheduleConditions.Create().Check();
        _ = new RegistryRebootPendingProbe().IsRebootPending();
    }

    // ---- 로컬 안전 스위치 ----

    [Fact]
    public async Task Does_not_run_when_safety_switch_cannot_be_read()
    {
        var module = new FakeModule("F-02", [Item("a")]);
        var rig = Build([module], safety: new Gate(readable: false));

        var result = await rig.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.SafetyUnavailable, result.Outcome);
        Assert.False(module.Scanned);
        Assert.Empty(module.Applied);
        Assert.Equal(ScheduledOutcome.SafetyUnavailable, rig.State.Load().LastOutcome);
    }

    [Fact]
    public async Task Disabled_module_is_left_out_of_the_run()
    {
        var off = new FakeModule("F-02", [Item("a")]);
        var on = new FakeModule("F-05", [Item("b")]);
        var rig = Build([off, on], safety: new Gate(modules: ["F-02"]));

        var result = await rig.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Equal(ScheduledOutcome.Completed, result.Outcome);
        Assert.False(off.Scanned);
        Assert.Equal(["b"], on.Applied);
        Assert.Equal(1, result.ModuleCount);
    }

    [Fact]
    public async Task Revoked_rule_item_is_not_applied()
    {
        var module = new FakeModule("F-02", [Item("a"), Item("b")]);
        var rig = Build([module], safety: new Gate(rules: ["a"]));

        await rig.Cleaner.RunAsync(new SchedulerSettings(), TestContext.Current.CancellationToken);

        Assert.Equal(["b"], module.Applied);
    }
}
