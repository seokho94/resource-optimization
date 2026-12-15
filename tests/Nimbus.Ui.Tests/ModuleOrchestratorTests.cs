using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Services.Orchestration;
using Xunit;
using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Ui.Tests;

public sealed class ModuleOrchestratorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-ui-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>항목 ID 접두어와 범위를 정해 만드는 가짜 모듈. 적용한 대상을 <see cref="Applied"/>에 기록한다.</summary>
    private sealed class FakeModule(string id, ChangeScope scope, int order, int count, List<string> applied, Action<string>? onApply = null) : IOptimizationModule
    {
        public ModuleDescriptor Descriptor { get; } = new(
            id, "fake." + id, ModuleCategory.Startup,
            scope == ChangeScope.User ? ScopeSupport.User : ScopeSupport.Machine,
            scope == ChangeScope.User ? ElevationRequirement.None : ElevationRequirement.Required,
            RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, false, TimeSpan.FromSeconds(5), order);

        private TargetRef Ref(int i) => new() { Type = TargetType.RegistryValue, Hive = "HKCU", Key = @"Software\Fake\" + id, ValueName = "v" + i };

        public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct) =>
            Task.FromResult(new ScanResult(1, id, ctx.Clock.UtcNow, "26200.0", null, ScanStatus.Completed,
                [.. Enumerable.Range(1, count).Select(i => new ScanItem(
                    $"{id}:{i}", Ref(i), new ResourceKey("fake"), $"item {i}", null, scope, RiskLevel.Low, RollbackKind.Full, true,
                    new TargetState { Exists = true, Data = "1" }, new TargetState { Exists = true, Data = "0" }, null, null, [], "fp" + i))],
                new ScanCoverage(0, false, null), []));

        public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
        {
            var changes = scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId))
                .Select((i, n) => new PlannedChange($"{id}-i{n + 1}", id, "disable", i.Target, i.Current, i.Proposed, i.Scope, i.Risk,
                    i.Rollback, Nimbus.Engine.Model.PolicyDecision.Allowed, i.Fingerprint, new Dictionary<string, string>()))
                .ToList();
            return ValueTask.FromResult(new ChangeSet("cs-" + id, id, changes, [], "hash-" + id, scope == ChangeScope.Machine,
                RestorePointRequirement.None, 0, null));
        }

        public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => Task.FromResult<TargetState?>(null);

        public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new BackupRecord(change.ExpectedBefore!, [], ctx.Clock.UtcNow, BackupHash.Compute(change.ExpectedBefore!)));

        public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
        {
            applied.Add(change.ItemId);
            onApply?.Invoke(change.ItemId);
            return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
        }

        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, change.Desired, null));

        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
    }

    private sealed class FakeChannel(ElevatedBatchStatus status = ElevatedBatchStatus.Completed, bool ok = true) : IElevatedBatchChannel
    {
        public List<ApplyBatchPayload> Batches { get; } = [];

        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct)
        {
            Batches.Add(payload);
            onProgress?.Invoke(new IpcProgress { Seq = 1, Percent = 100, Message = payload.Items[0].ModuleId });
            IpcResponse? response = status == ElevatedBatchStatus.Completed ? new IpcResponse { Seq = 1, Ok = ok } : null;
            return Task.FromResult(new ElevatedBatchResult(status, response));
        }
    }

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }

    private (ModuleOrchestrator Orchestrator, HistoryStore Store) Create(FakeChannel channel, params ModuleRegistration[] modules) =>
        Create(channel, null, null, modules);

    private (ModuleOrchestrator Orchestrator, HistoryStore Store) Create(
        FakeChannel channel, Nimbus.Core.Safety.ISafetyGate? gate, Nimbus.Ui.Services.SafeModeState? safeMode, params ModuleRegistration[] modules)
    {
        var registry = ModuleRegistry.Create(HostKind.Ui, modules);
        var store = new HistoryStore(_root);
        var sessions = new ModuleSessionService(store, SessionScope.User, _ => _env.CreateMutationContext());
        return (new ModuleOrchestrator(registry, _env.CreateScanContext, _env.CreatePreviewContext(), sessions, channel, _env.Clock, gate, safeMode), store);
    }

    private static ModuleRegistration Register(FakeModule module) => new(module.Descriptor, () => module);

    private static async Task<(IReadOnlyList<ModuleScanOutcome> Scans, ApplyPlan Plan)> ScanAndPlanAsync(ModuleOrchestrator orchestrator)
    {
        IReadOnlyList<ModuleScanOutcome> scans = await orchestrator.ScanAsync(null, CancellationToken.None);
        var selections = scans.Where(s => s.Scan is not null)
            .ToDictionary(s => s.Descriptor.Id, s => ModuleOrchestrator.DefaultSelection(s.Scan!));
        ApplyPlan plan = await orchestrator.PreviewAsync(scans, selections, null, CancellationToken.None);
        return (scans, plan);
    }

    private sealed class Gate(string[]? modules = null) : Nimbus.Core.Safety.ISafetyGate
    {
        public bool IsReadable => true;
        public List<string> Disabled { get; } = [.. modules ?? []];
        public bool IsModuleDisabled(string moduleId) => Disabled.Contains(moduleId);
        public bool IsRuleRevoked(string ruleId) => false;
        public void Refresh() { }
    }

    [Fact]
    public async Task Disabled_module_is_reported_paused_and_not_scanned()
    {
        var applied = new List<string>();
        var (orchestrator, _) = Create(new FakeChannel(), new Gate(["A"]), null,
            Register(new FakeModule("A", ChangeScope.User, 1, 1, applied)), Register(new FakeModule("B", ChangeScope.User, 2, 1, applied)));

        var scans = await orchestrator.ScanAsync(null, CancellationToken.None);

        ModuleScanOutcome paused = Assert.Single(scans, s => s.Descriptor.Id == "A");
        Assert.True(paused.Paused);
        Assert.Null(paused.Scan);
        Assert.NotNull(Assert.Single(scans, s => s.Descriptor.Id == "B").Scan);
    }

    [Fact]
    public async Task Module_disabled_after_preview_is_skipped_at_apply_time()
    {
        var applied = new List<string>();
        var gate = new Gate();
        var (orchestrator, _) = Create(new FakeChannel(), gate, null,
            Register(new FakeModule("A", ChangeScope.User, 1, 1, applied)), Register(new FakeModule("B", ChangeScope.User, 2, 1, applied)));
        var (_, plan) = await ScanAndPlanAsync(orchestrator);

        gate.Disabled.Add("B"); // 진행 중에 꺼짐: 남은 모듈만 건너뛴다.
        await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);

        Assert.Equal(["A-i1"], applied);
    }

    [Fact]
    public async Task Safe_mode_blocks_apply()
    {
        var applied = new List<string>();
        var (orchestrator, _) = Create(new FakeChannel(), null, new Nimbus.Ui.Services.SafeModeState { IsActive = true },
            Register(new FakeModule("A", ChangeScope.User, 1, 1, applied)));
        var (_, plan) = await ScanAndPlanAsync(orchestrator);

        await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);

        Assert.Empty(applied);
    }

    [Fact]
    public async Task Scan_plan_apply_records_the_user_scope_session_in_history()
    {
        var applied = new List<string>();
        var user = new FakeModule("U-1", ChangeScope.User, 100, 2, applied);
        var machine = new FakeModule("M-1", ChangeScope.Machine, 200, 1, applied);
        var channel = new FakeChannel();
        var (orchestrator, store) = Create(channel, Register(user), Register(machine));

        var stages = new List<OrchestrationStage>();
        var progress = new SyncProgress<OrchestrationProgress>(p => stages.Add(p.Stage));
        IReadOnlyList<ModuleScanOutcome> scans = await orchestrator.ScanAsync(progress, CancellationToken.None);
        Assert.Equal(["U-1", "M-1"], scans.Select(s => s.Descriptor.Id));
        Assert.All(scans, s => Assert.NotNull(s.Scan));

        var selections = scans.ToDictionary(s => s.Descriptor.Id, s => ModuleOrchestrator.DefaultSelection(s.Scan!));
        ApplyPlan plan = await orchestrator.PreviewAsync(scans, selections, progress, CancellationToken.None);
        Assert.Equal(3, plan.ChangeCount);
        Assert.Empty(applied); // 미리보기는 아무것도 바꾸지 않는다.

        ApplyReport report = await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, progress, CancellationToken.None);

        Assert.Contains(OrchestrationStage.Scan, stages);
        Assert.Contains(OrchestrationStage.Plan, stages);
        Assert.Contains(OrchestrationStage.Apply, stages);
        Assert.Equal(["U-1-i1", "U-1-i2"], applied); // 시스템 범위 항목은 UI 프로세스에서 실행하지 않는다.
        Assert.False(report.Cancelled);
        Assert.Equal(2, report.UserSucceeded);

        SessionRecord session = Assert.Single(report.UserSessions);
        Assert.Equal(SessionScope.User, session.Scope);
        Assert.Equal("hash-U-1", session.PlanHash);

        // HistoryStore에서 다시 읽은 세션과 저널로 확인한다.
        string path = Assert.Single(store.ListSessionFiles());
        SessionRecord stored = store.ReadSession(path);
        Assert.Equal(session.SessionId, stored.SessionId);
        Assert.Equal(2, stored.Items.Count(i => i.State == ItemState.Verified));
        Assert.True(File.Exists(store.JournalPath(session.SessionId)));
    }

    [Fact]
    public async Task Machine_scope_items_go_through_the_ipc_channel_as_one_apply_batch()
    {
        var applied = new List<string>();
        var channel = new FakeChannel();
        var (orchestrator, store) = Create(channel,
            Register(new FakeModule("U-1", ChangeScope.User, 100, 1, applied)),
            Register(new FakeModule("M-1", ChangeScope.Machine, 200, 2, applied)));
        var (_, plan) = await ScanAndPlanAsync(orchestrator);

        ApplyReport report = await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);

        ApplyBatchPayload batch = Assert.Single(channel.Batches);
        Assert.Equal(["M-1:1", "M-1:2"], batch.Items.Select(i => i.TargetId));
        Assert.All(batch.Items, i =>
        {
            Assert.Equal("M-1", i.ModuleId);
            Assert.Equal("disable", i.Operation);
        });
        Assert.EndsWith("-m", batch.SessionId); // 시스템 범위 세션 ID
        Assert.Equal(MachineApplyStatus.Completed, report.Machine.Status);
        Assert.True(report.Machine.Ok);
        Assert.Equal(2, report.Machine.ItemCount);
        Assert.DoesNotContain(applied, a => a.StartsWith("M-1", StringComparison.Ordinal));
        Assert.Single(store.ListSessionFiles()); // UI 저장소에는 사용자 범위 세션만 남는다.
    }

    [Theory]
    [InlineData(ElevatedBatchStatus.ElevationDeclined, MachineApplyStatus.ElevationDeclined)]
    [InlineData(ElevatedBatchStatus.Unavailable, MachineApplyStatus.Unavailable)]
    public async Task Elevation_failure_is_reported_and_user_items_still_apply(ElevatedBatchStatus channelStatus, MachineApplyStatus expected)
    {
        var applied = new List<string>();
        var (orchestrator, _) = Create(new FakeChannel(channelStatus),
            Register(new FakeModule("U-1", ChangeScope.User, 100, 1, applied)),
            Register(new FakeModule("M-1", ChangeScope.Machine, 200, 1, applied)));
        var (_, plan) = await ScanAndPlanAsync(orchestrator);

        ApplyReport report = await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);

        Assert.Equal(expected, report.Machine.Status);
        Assert.False(report.Machine.Ok);
        Assert.Equal(["U-1-i1"], applied);
        Assert.Equal(1, report.UserSucceeded);
    }

    [Fact]
    public async Task Cancel_request_stops_remaining_items_and_modules()
    {
        var applied = new List<string>();
        using var cts = new CancellationTokenSource();
        var channel = new FakeChannel();
        var first = new FakeModule("U-1", ChangeScope.User, 100, 3, applied, onApply: _ => cts.Cancel());
        var second = new FakeModule("U-2", ChangeScope.User, 200, 2, applied);
        var machine = new FakeModule("M-1", ChangeScope.Machine, 300, 1, applied);
        var (orchestrator, _) = Create(channel, Register(first), Register(second), Register(machine));
        var (_, plan) = await ScanAndPlanAsync(orchestrator);

        ApplyReport report = await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, cts.Token);

        Assert.Equal(["U-1-i1"], applied); // 진행 중이던 항목만 마치고 나머지는 실행하지 않는다.
        Assert.True(report.Cancelled);
        SessionRecord session = Assert.Single(report.UserSessions); // 두 번째 모듈은 시작하지 않는다.
        Assert.Equal(1, session.Result!.Succeeded);
        Assert.Equal(2, session.Result.Skipped);
        Assert.Equal(2, session.Items.Count(i => i.State == ItemState.Skipped));
        Assert.Empty(channel.Batches); // 작업자도 호출하지 않는다.
        Assert.Equal(MachineApplyStatus.Cancelled, report.Machine.Status);
    }

    [Fact]
    public async Task Scan_failure_in_one_module_does_not_stop_the_others()
    {
        var applied = new List<string>();
        var ok = new FakeModule("U-1", ChangeScope.User, 200, 1, applied);
        var brokenDescriptor = new FakeModule("U-0", ChangeScope.User, 100, 1, applied).Descriptor;
        var broken = new ModuleRegistration(brokenDescriptor, () => new ThrowingModule(brokenDescriptor));
        var (orchestrator, _) = Create(new FakeChannel(), broken, Register(ok));

        IReadOnlyList<ModuleScanOutcome> scans = await orchestrator.ScanAsync(null, CancellationToken.None);

        Assert.Null(scans[0].Scan);
        Assert.Equal(ErrorCodes.Precondition, scans[0].ErrorCode);
        Assert.NotNull(scans[1].Scan);
    }

    private sealed class ThrowingModule(ModuleDescriptor descriptor) : IOptimizationModule
    {
        public ModuleDescriptor Descriptor { get; } = descriptor;
        public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct) => throw new InvalidOperationException("boom");
        public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct) => throw new NotSupportedException();
        public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => throw new NotSupportedException();
        public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
        public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
    }
}
