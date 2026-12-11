using System.Resources;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Xunit;
using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Ui.Tests;

/// <summary>S-03~S-06 흐름: 가짜 모듈로 화면 전환, 선택 항목만 적용, 취소·부분 실패 표시, F-18 전후 비교를 확인한다.</summary>
public sealed class ScanFlowViewModelTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-flow-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>값 이름 v1..vN 항목을 가진 가짜 모듈. 적용한 값 이름을 기록하고, 지정한 값 이름은 실패시킨다.</summary>
    private sealed class FakeModule(
        string id, ChangeScope scope, int order, int count, List<string> applied,
        Action<string>? onApply = null, Action? onScan = null, string[]? failValues = null) : IOptimizationModule
    {
        public ModuleDescriptor Descriptor { get; } = new(
            id, "fake." + id, ModuleCategory.Startup,
            scope == ChangeScope.User ? ScopeSupport.User : ScopeSupport.Machine,
            scope == ChangeScope.User ? ElevationRequirement.None : ElevationRequirement.Required,
            RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, false, TimeSpan.FromSeconds(5), order);

        private TargetRef Ref(int i) => new() { Type = TargetType.RegistryValue, Hive = "HKCU", Key = @"Software\Fake\" + id, ValueName = "v" + i };

        public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
        {
            onScan?.Invoke();
            return Task.FromResult(new ScanResult(1, id, ctx.Clock.UtcNow, "26200.0", null, ScanStatus.Completed,
                [.. Enumerable.Range(1, count).Select(i => new ScanItem(
                    $"{id}:{i}", Ref(i), new ResourceKey("fake"), $"{id} item {i}", null, scope, RiskLevel.Low, RollbackKind.Full, true,
                    new TargetState { Exists = true, Data = "1" }, new TargetState { Exists = true, Data = "0" }, 1000 * i, null, [], "fp" + i))],
                new ScanCoverage(0, false, null), []));
        }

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
            string value = change.Target.ValueName!;
            applied.Add($"{id}/{value}");
            onApply?.Invoke(value);
            bool ok = failValues is null || !failValues.Contains(value);
            return Task.FromResult(new ApplyOutcome(ok, change.Desired, null, ok ? 1 : 0, 0, 0, false, ok ? null : new ErrorInfo("E_FAKE")));
        }

        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, change.Desired, null));

        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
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

    private sealed class FakeChannel(ElevatedBatchStatus status = ElevatedBatchStatus.Completed) : IElevatedBatchChannel
    {
        public List<ApplyBatchPayload> Batches { get; } = [];

        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct)
        {
            Batches.Add(payload);
            IpcResponse? response = status == ElevatedBatchStatus.Completed ? new IpcResponse { Seq = 1, Ok = true } : null;
            return Task.FromResult(new ElevatedBatchResult(status, response));
        }
    }

    /// <summary>호출할 때마다 미리 정한 스냅숏을 차례로 돌려주는 가짜 상태 원본(적용 전, 적용 후 순서).</summary>
    private sealed class FakeStatus(params HealthSnapshot?[] snapshots) : IHomeStatusSource
    {
        private int _next;

        public HealthSnapshot? CaptureHealth() => _next < snapshots.Length ? snapshots[_next++] : null;

        public SessionRecord? LastApplySession() => null;
    }

    private static HealthSnapshot Health(long freeBytes, int startup) => new()
    {
        CapturedAt = DateTimeOffset.UtcNow,
        SystemVolume = "C:",
        DiskFreeBytes = freeBytes,
        DiskTotalBytes = 200L << 30,
        MemoryTotalBytes = 16L << 30,
        MemoryAvailableBytes = 4L << 30,
        StartupItemCount = startup,
        UptimeSeconds = 100,
        StabilityWindowDays = 30,
    };

    private ScanFlowViewModel Create(IHomeStatusSource status, FakeChannel channel, params IOptimizationModule[] modules)
    {
        var registry = ModuleRegistry.Create(HostKind.Ui, modules.Select(m => new ModuleRegistration(m.Descriptor, () => m)));
        var sessions = new ModuleSessionService(new HistoryStore(_root), SessionScope.User, _ => _env.CreateMutationContext());
        var orchestrator = new ModuleOrchestrator(registry, _env.CreateScanContext, _env.CreatePreviewContext(), sessions, channel, _env.Clock);
        return new ScanFlowViewModel(new LocalizationService(Resources, LocalizationService.English), orchestrator, status);
    }

    private static List<ScanFlowStage> TrackStages(ScanFlowViewModel flow)
    {
        var stages = new List<ScanFlowStage>();
        flow.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanFlowViewModel.Stage))
                stages.Add(flow.Stage);
        };
        return stages;
    }

    [Fact]
    public async Task Flow_moves_through_scan_results_preview_apply_and_done_and_applies_only_selected_items()
    {
        var applied = new List<string>();
        var user = new FakeModule("U-1", ChangeScope.User, 100, 3, applied);
        var flow = Create(new FakeStatus(Health(10L << 30, 8), Health(12L << 30, 7)), new FakeChannel(), user);
        var stages = TrackStages(flow);

        await flow.StartAsync();
        Assert.Equal(ScanFlowStage.Results, flow.Stage);
        Assert.Equal(3, flow.SelectedCount);
        Assert.Empty(applied); // 스캔과 미리보기는 아무것도 바꾸지 않는다.

        ScanItemViewModel second = flow.AllItems.Single(i => i.TargetId == "U-1:2");
        second.IsSelected = false;
        Assert.Equal(2, flow.SelectedCount);

        await flow.ReviewAsync();
        Assert.Equal(ScanFlowStage.Preview, flow.Stage);
        Assert.Equal(2, flow.PreviewRows.Count);
        Assert.Empty(applied);

        await flow.ApplyAsync();

        Assert.Equal(ScanFlowStage.Done, flow.Stage);
        Assert.Equal(["U-1/v1", "U-1/v3"], applied); // 해제한 항목은 적용하지 않는다.
        Assert.Equal(2, flow.SucceededCount);
        Assert.False(flow.HasPartialFailure);
        Assert.Equal(
            [ScanFlowStage.Scanning, ScanFlowStage.Results, ScanFlowStage.Preview, ScanFlowStage.Applying, ScanFlowStage.Done],
            stages);
    }

    [Fact]
    public async Task Effect_report_compares_the_snapshots_before_and_after_apply()
    {
        var user = new FakeModule("U-1", ChangeScope.User, 100, 1, []);
        var flow = Create(new FakeStatus(Health(10L << 30, 8), Health(12L << 30, 7)), new FakeChannel(), user);
        await flow.StartAsync();
        await flow.ReviewAsync();
        await flow.ApplyAsync();

        Assert.True(flow.HasEffect);
        Assert.Equal("+2 GB", flow.DiskDeltaText);
        Assert.Equal("-1", flow.StartupDeltaText);
    }

    [Fact]
    public async Task Effect_report_shows_a_worse_value_as_negative_and_missing_snapshot_as_unavailable()
    {
        var user = new FakeModule("U-1", ChangeScope.User, 100, 1, []);
        var worse = Create(new FakeStatus(Health(12L << 30, 7), Health(11L << 30, 7)), new FakeChannel(), user);
        await worse.StartAsync();
        await worse.ReviewAsync();
        await worse.ApplyAsync();
        Assert.Equal("-1 GB", worse.DiskDeltaText);

        var unknown = Create(new FakeStatus(null, null), new FakeChannel(), user);
        await unknown.StartAsync();
        await unknown.ReviewAsync();
        await unknown.ApplyAsync();
        Assert.False(unknown.HasEffect);
        Assert.True(unknown.HasNoEffect);
    }

    [Fact]
    public async Task Cancelling_the_scan_keeps_only_finished_scanner_results()
    {
        var applied = new List<string>();
        ScanFlowViewModel? flow = null;
        var first = new FakeModule("U-1", ChangeScope.User, 100, 1, applied, onScan: () => flow!.Cancel());
        var second = new FakeModule("U-2", ChangeScope.User, 200, 1, applied);
        flow = Create(new EmptyHomeStatusSource(), new FakeChannel(), first, second);

        await flow.StartAsync();

        Assert.Equal(ScanFlowStage.Results, flow.Stage);
        Assert.Equal(["U-1"], flow.Modules.Select(m => m.ModuleId));
        Assert.True(flow.HasScanNotice);
        Assert.Contains("cancelled", flow.ScanNoticeText);
    }

    [Fact]
    public async Task Cancelling_the_apply_is_shown_on_the_result_screen()
    {
        var applied = new List<string>();
        ScanFlowViewModel? flow = null;
        var first = new FakeModule("U-1", ChangeScope.User, 100, 3, applied, onApply: _ => flow!.Cancel());
        var second = new FakeModule("U-2", ChangeScope.User, 200, 2, applied);
        var channel = new FakeChannel();
        flow = Create(new EmptyHomeStatusSource(), channel, first, second);
        await flow.StartAsync();
        await flow.ReviewAsync();

        await flow.ApplyAsync();

        Assert.Equal(ScanFlowStage.Done, flow.Stage);
        Assert.Equal(["U-1/v1"], applied); // 진행 중이던 항목만 마친다.
        Assert.True(flow.WasCancelled);
        Assert.Equal(1, flow.SucceededCount);
        Assert.Equal(2, flow.SkippedCount);
        Assert.True(flow.HasPartialFailure);
        Assert.Contains("cancelled", flow.SummaryText);
        Assert.Empty(channel.Batches);
    }

    [Fact]
    public async Task Partial_failure_is_counted_and_shown_in_the_summary()
    {
        var user = new FakeModule("U-1", ChangeScope.User, 100, 3, [], failValues: ["v2"]);
        var flow = Create(new EmptyHomeStatusSource(), new FakeChannel(), user);
        await flow.StartAsync();
        await flow.ReviewAsync();

        await flow.ApplyAsync();

        Assert.Equal(2, flow.SucceededCount);
        Assert.Equal(1, flow.FailedCount);
        Assert.True(flow.HasPartialFailure);
        Assert.Contains("Partly applied", flow.SummaryText);
        Assert.Contains("Failed 1", flow.SummaryText);
    }

    [Fact]
    public async Task Machine_items_go_through_the_elevated_channel_and_a_declined_prompt_is_reported()
    {
        var applied = new List<string>();
        var user = new FakeModule("U-1", ChangeScope.User, 100, 1, applied);
        var machine = new FakeModule("M-1", ChangeScope.Machine, 200, 2, applied);
        var channel = new FakeChannel(ElevatedBatchStatus.ElevationDeclined);
        var flow = Create(new EmptyHomeStatusSource(), channel, user, machine);
        await flow.StartAsync();
        Assert.Equal(2, flow.SelectedAdminCount);
        await flow.ReviewAsync();
        Assert.Contains(flow.PreviewNotices, n => n.Contains("administrator"));

        await flow.ApplyAsync();

        Assert.Equal(["U-1/v1"], applied); // 시스템 범위 항목은 이 프로세스에서 실행하지 않는다.
        Assert.Equal(1, flow.SucceededCount);
        Assert.Equal(2, flow.SkippedCount);
        Assert.True(flow.HasMachineStatus);
        Assert.Contains("declined", flow.MachineStatusText);
    }

    [Fact]
    public async Task A_failing_scanner_is_shown_as_an_error_row_and_the_others_still_work()
    {
        var ok = new FakeModule("U-2", ChangeScope.User, 200, 1, []);
        var brokenDescriptor = new FakeModule("U-1", ChangeScope.User, 100, 1, []).Descriptor;
        var flow = Create(new EmptyHomeStatusSource(), new FakeChannel(), new ThrowingModule(brokenDescriptor), ok);

        await flow.StartAsync();

        Assert.True(flow.Modules[0].HasError);
        Assert.False(flow.Modules[1].HasError);
        Assert.Equal(1, flow.SelectedCount);
    }

    [Fact]
    public async Task Review_needs_at_least_one_selected_item()
    {
        var flow = Create(new EmptyHomeStatusSource(), new FakeChannel(), new FakeModule("U-1", ChangeScope.User, 100, 1, []));
        await flow.StartAsync();
        flow.ClearSelectionCommand.Execute(null);

        Assert.False(flow.ReviewCommand.CanExecute(null));
        await flow.ReviewAsync();
        Assert.Equal(ScanFlowStage.Results, flow.Stage);
    }

    [Fact]
    public async Task Closing_returns_to_idle_and_starting_again_rescans()
    {
        var flow = Create(new EmptyHomeStatusSource(), new FakeChannel(), new FakeModule("U-1", ChangeScope.User, 100, 1, []));
        await flow.StartAsync();
        await flow.ReviewAsync();
        await flow.ApplyAsync();

        flow.CloseCommand.Execute(null);
        Assert.Equal(ScanFlowStage.Idle, flow.Stage);
        Assert.Empty(flow.Modules);

        await flow.StartAsync();
        Assert.Equal(ScanFlowStage.Results, flow.Stage);
        Assert.Equal(1, flow.SelectedCount);
    }

    [Fact]
    public void Shell_scan_button_opens_the_flow_page_and_starts_scanning()
    {
        var localization = new LocalizationService(Resources, LocalizationService.English);
        var shell = new ShellViewModel(localization, new NoopTheme(),
            new MemorySettingsStore { Current = new Nimbus.Ui.Services.UserSettings { OnboardingCompleted = true } });

        shell.Home.StartScanCommand.Execute(null);

        Assert.Equal(PageId.Scan, shell.CurrentPage);
        Assert.True(shell.IsScanPage);
        Assert.False(shell.IsPlaceholderPage);
        Assert.Equal("Scan and clean up", shell.CurrentTitle);
    }

    [Fact]
    public void Flow_strings_exist_in_both_languages()
    {
        string[] keys =
        [
            "Flow_Title", "Flow_ProgressCount", "Flow_ScanCancelled", "Flow_ResultsHeadline", "Flow_SelectionValue", "Flow_PreviewHeadline",
            "Flow_NoticeRestorePoint", "Flow_SummaryOk", "Flow_SummaryPartial", "Flow_SummaryCancelled", "Flow_MachineDeclined", "Flow_EffectTitle",
        ];
        foreach (string key in keys)
        {
            Assert.False(string.IsNullOrEmpty(Resources.GetString(key, LocalizationService.Korean)), key);
            Assert.False(string.IsNullOrEmpty(Resources.GetString(key, LocalizationService.English)), key);
        }
    }

    private sealed class NoopTheme : IThemeApplier
    {
        public void Apply(AppTheme theme) { }
    }
}
