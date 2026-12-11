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
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Xunit;
using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Ui.Tests;

/// <summary>S-07: 범주별 크기 합계, 선택한 항목만 정리, 관리자 항목 표시, 정리 범주가 아닌 모듈 제외를 확인한다.</summary>
public sealed class CleanupViewModelTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-cleanup-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>항목 크기 {sizes[i]}바이트의 가짜 모듈. 적용한 대상을 기록한다. <paramref name="machineIndex"/> 항목만 시스템 범위다.</summary>
    private sealed class FakeModule(string id, ModuleCategory category, long[] sizes, List<string> applied, int machineIndex = -1) : IOptimizationModule
    {
        public ModuleDescriptor Descriptor { get; } = new(
            id, "fake." + id, category, ScopeSupport.User | ScopeSupport.Machine, ElevationRequirement.Partial,
            RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, false, TimeSpan.FromSeconds(5), 100);

        public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct) =>
            Task.FromResult(new ScanResult(1, id, ctx.Clock.UtcNow, "26200.0", null, ScanStatus.Completed,
                [.. sizes.Select((size, n) => new ScanItem(
                    $"{id}:{n}", new TargetRef { Type = TargetType.RegistryValue, Hive = "HKCU", Key = @"Software\Fake\" + id, ValueName = "v" + n },
                    new ResourceKey("fake"), $"{id} item {n}", null,
                    n == machineIndex ? ChangeScope.Machine : ChangeScope.User, RiskLevel.Low, RollbackKind.Full, true,
                    new TargetState { Exists = true, Data = "1" }, new TargetState { Exists = true, Data = "0" },
                    size, null, [], "fp" + n, new Dictionary<string, string> { ["root"] = "UserTemp" }))],
                new ScanCoverage(0, false, null), []));

        public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
        {
            var changes = scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId))
                .Select((i, n) => new PlannedChange($"{id}-i{n + 1}", id, "disable", i.Target, i.Current, i.Proposed, i.Scope, i.Risk,
                    i.Rollback, Nimbus.Engine.Model.PolicyDecision.Allowed, i.Fingerprint, new Dictionary<string, string>()))
                .ToList();
            return ValueTask.FromResult(new ChangeSet("cs-" + id, id, changes, [], "hash-" + id, false, RestorePointRequirement.None, 0, null));
        }

        public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => Task.FromResult<TargetState?>(null);

        public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new BackupRecord(change.ExpectedBefore!, [], ctx.Clock.UtcNow, BackupHash.Compute(change.ExpectedBefore!)));

        public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
        {
            applied.Add($"{id}/{change.Target.ValueName}");
            return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
        }

        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, change.Desired, null));

        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
    }

    private sealed class NoChannel : IElevatedBatchChannel
    {
        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct) =>
            Task.FromResult(new ElevatedBatchResult(ElevatedBatchStatus.Unavailable, null));
    }

    private CleanupViewModel Create(params IOptimizationModule[] modules)
    {
        var registry = ModuleRegistry.Create(HostKind.Ui, modules.Select(m => new ModuleRegistration(m.Descriptor, () => m)));
        var sessions = new ModuleSessionService(new HistoryStore(_root), SessionScope.User, _ => _env.CreateMutationContext());
        var orchestrator = new ModuleOrchestrator(registry, _env.CreateScanContext, _env.CreatePreviewContext(), sessions, new NoChannel(), _env.Clock);
        return new CleanupViewModel(new LocalizationService(Resources, LocalizationService.English), orchestrator);
    }

    [Fact]
    public async Task Lists_only_cleanup_categories_with_size_totals_and_path_preview()
    {
        var vm = Create(
            new FakeModule("C-1", ModuleCategory.Cleanup, [1000, 2000, 3000], []),
            new FakeModule("C-2", ModuleCategory.Cleanup, [500], []),
            new FakeModule("S-1", ModuleCategory.Startup, [9999], []));

        await vm.LoadAsync();

        Assert.Equal(["C-1", "C-2"], vm.Categories.Select(c => c.ModuleId));
        Assert.Equal(6000, vm.Categories[0].TotalBytes);
        Assert.Equal(500, vm.Categories[1].TotalBytes);
        Assert.Equal(6500, vm.TotalBytes);
        Assert.Equal("UserTemp", vm.Categories[0].Items[0].PathPreview);
    }

    [Fact]
    public async Task Selection_changes_the_selected_count_and_bytes_and_flags_admin_items()
    {
        var vm = Create(new FakeModule("C-1", ModuleCategory.Cleanup, [1000, 2000, 3000], [], machineIndex: 2));
        await vm.LoadAsync();

        Assert.Equal(3, vm.SelectedCount);
        Assert.Equal(6000, vm.SelectedBytes);
        Assert.True(vm.Categories[0].HasAdminItems);
        Assert.Equal(1, vm.SelectedAdminCount);

        vm.Categories[0].Items[2].IsSelected = false;
        Assert.Equal(2, vm.SelectedCount);
        Assert.Equal(3000, vm.SelectedBytes);
        Assert.Equal(0, vm.SelectedAdminCount);
        Assert.Equal(3000, vm.Categories[0].SelectedBytes);
    }

    [Fact]
    public async Task Apply_requires_confirmation_and_cleans_only_the_selected_items()
    {
        var applied = new List<string>();
        var vm = Create(new FakeModule("C-1", ModuleCategory.Cleanup, [1000, 2000, 3000], applied));
        await vm.LoadAsync();
        vm.Categories[0].Items[1].IsSelected = false;

        vm.CleanCommand.Execute(null);
        Assert.True(vm.IsConfirming);
        Assert.Empty(applied); // 확인 전에는 아무것도 바꾸지 않는다.

        await vm.ApplyAsync();

        Assert.False(vm.IsConfirming);
        Assert.Equal(["C-1/v0", "C-1/v2"], applied);
        Assert.True(vm.HasResult);
    }

    [Fact]
    public async Task Cancelling_the_confirmation_changes_nothing()
    {
        var applied = new List<string>();
        var vm = Create(new FakeModule("C-1", ModuleCategory.Cleanup, [1000], applied));
        await vm.LoadAsync();

        vm.CleanCommand.Execute(null);
        vm.CancelConfirmCommand.Execute(null);

        Assert.False(vm.IsConfirming);
        Assert.Empty(applied);
    }

    [Fact]
    public async Task Apply_with_nothing_selected_does_nothing()
    {
        var applied = new List<string>();
        var vm = Create(new FakeModule("C-1", ModuleCategory.Cleanup, [1000], applied));
        await vm.LoadAsync();
        vm.Categories[0].Items[0].IsSelected = false;

        Assert.False(vm.CleanCommand.CanExecute(null));
        await vm.ApplyAsync();
        Assert.Empty(applied);
    }
}
