using System.Resources;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Modules.Privacy;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Xunit;
using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Ui.Tests;

/// <summary>S-09: 권장 항목 표시, 개별·일괄 적용, 되돌리기(저장된 세션의 변경 전 값), 조직 정책 항목 제외를 확인한다.</summary>
public sealed class PrivacyViewModelTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-privacy-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>값 3개(p0~p2)를 가진 가짜 프라이버시 모듈. <see cref="Applied"/>가 '끔' 상태이고, 적용·되돌리기가 이 집합을 바꾼다.</summary>
    private sealed class FakePrivacyModule(string orgPolicyTarget = "") : IOptimizationModule
    {
        public HashSet<string> Applied { get; } = [];

        public ModuleDescriptor Descriptor { get; } = new(
            "F-10", "fake.privacy", ModuleCategory.Privacy, ScopeSupport.User, ElevationRequirement.None,
            RiskLevel.Low, RollbackKind.Full, HostKind.Ui, false, false, TimeSpan.FromSeconds(5), 200);

        private static TargetRef Target(string name) =>
            new() { Type = TargetType.RegistryValue, Hive = "HKCU", View = "64", Key = @"Software\Fake\Privacy", ValueName = name };

        private static TargetState On => new() { Exists = true, Data = "1" };

        private static TargetState Off => new() { Exists = true, Data = "0" };

        public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
        {
            var items = new[] { "p0", "p1", "p2" }.Select(name =>
            {
                bool off = Applied.Contains(name);
                bool org = name == orgPolicyTarget;
                var badges = new List<string>();
                if (org) badges.Add(PrivacyModule.OrgPolicyBadge);
                if (off) badges.Add(PrivacyModule.AppliedBadge);
                return new ScanItem(
                    $"privacy.{name}:{name}", Target(name), new ResourceKey("privacy.item"), "literal " + name, null,
                    ChangeScope.User, RiskLevel.Low, RollbackKind.Full, !org && !off,
                    off ? Off : On, off ? null : Off, null, 1, badges, "fp-" + name + off,
                    new Dictionary<string, string>
                    {
                        ["name.ko"] = "이름 " + name, ["name.en"] = "Name " + name,
                        ["description.ko"] = "설명 " + name, ["description.en"] = "Description " + name,
                        ["loses.ko"] = "잃는 것 " + name, ["loses.en"] = "Loses " + name,
                    });
            }).ToList();
            return Task.FromResult(new ScanResult(1, Descriptor.Id, ctx.Clock.UtcNow, "26200.0", null, ScanStatus.Completed,
                items, new ScanCoverage(0, false, null), []));
        }

        public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
        {
            var changes = scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId) && i.Proposed is not null)
                .Select((i, n) => new PlannedChange($"i-{n + 1}", Descriptor.Id, "SetPrivacyValue", i.Target, i.Current, i.Proposed,
                    i.Scope, i.Risk, i.Rollback, Nimbus.Engine.Model.PolicyDecision.Allowed, i.Fingerprint, new Dictionary<string, string>()))
                .ToList();
            return ValueTask.FromResult(new ChangeSet("cs", Descriptor.Id, changes, [], "hash", false, RestorePointRequirement.None, 0, null));
        }

        public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
            Task.FromResult<TargetState?>(Applied.Contains(target.ValueName!) ? Off : On);

        public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new BackupRecord(change.ExpectedBefore!, [], ctx.Clock.UtcNow, BackupHash.Compute(change.ExpectedBefore!)));

        public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
        {
            Applied.Add(change.Target.ValueName!);
            return Task.FromResult(new ApplyOutcome(true, Off, null, 1, 0, 0, false, null));
        }

        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, Off, null));

        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
        {
            Applied.Remove(TargetKeys.Parse(request.Token.TargetKey)!.ValueName!);
            return Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
        }
    }

    private sealed class NoChannel : IElevatedBatchChannel
    {
        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct) =>
            Task.FromResult(new ElevatedBatchResult(ElevatedBatchStatus.Unavailable, null));
    }

    private PrivacyViewModel Create(FakePrivacyModule module, string lang = "en-US")
    {
        var registry = ModuleRegistry.Create(HostKind.Ui, [new ModuleRegistration(module.Descriptor, () => module)]);
        var sessions = new ModuleSessionService(new HistoryStore(_root), SessionScope.User, _ => _env.CreateMutationContext());
        var orchestrator = new ModuleOrchestrator(registry, _env.CreateScanContext, _env.CreatePreviewContext(), sessions, new NoChannel(), _env.Clock);
        var localization = new LocalizationService(Resources, System.Globalization.CultureInfo.GetCultureInfo(lang));
        return new PrivacyViewModel(localization, orchestrator, new ModuleRollbackService(registry, sessions));
    }

    [Fact]
    public async Task Shows_recommended_items_with_description_in_the_current_language()
    {
        var module = new FakePrivacyModule();
        module.Applied.Add("p1");

        var en = Create(module);
        await en.LoadAsync();
        Assert.Equal(["Name p0", "Name p1", "Name p2"], en.Items.Select(i => i.Name));
        Assert.Equal("Description p0", en.Items[0].Description);
        Assert.Equal("Loses p0", en.Items[0].Loses);
        Assert.True(en.Items[1].IsApplied);
        Assert.Equal(1, en.AppliedCount);
        Assert.Equal(2, en.PendingCount);

        var ko = Create(module, "ko-KR");
        await ko.LoadAsync();
        Assert.Equal("이름 p0", ko.Items[0].Name);
        Assert.Equal("설명 p0", ko.Items[0].Description);
    }

    [Fact]
    public async Task Applying_one_item_changes_only_that_item()
    {
        var module = new FakePrivacyModule();
        var vm = Create(module);
        await vm.LoadAsync();

        await vm.ApplyAsync(vm.Items[1]);

        Assert.Equal(["p1"], module.Applied);
        Assert.True(vm.Items[1].IsApplied);
        Assert.False(vm.Items[0].IsApplied);
        Assert.True(vm.Items[1].CanUndo);
    }

    [Fact]
    public async Task Bulk_apply_applies_every_pending_recommended_item_and_skips_org_policy()
    {
        var module = new FakePrivacyModule(orgPolicyTarget: "p2");
        var vm = Create(module);
        await vm.LoadAsync();
        Assert.Equal(2, vm.PendingCount);

        await vm.ApplyAllAsync();

        Assert.Equal(["p0", "p1"], module.Applied.Order());
        Assert.Equal(0, vm.PendingCount);
        Assert.False(vm.Items[2].IsApplied);
        Assert.True(vm.Items[2].IsOrgPolicy);
        Assert.False(vm.ApplyAllCommand.CanExecute(null));
        Assert.True(vm.HasResult);
    }

    [Fact]
    public async Task Undo_restores_one_item_and_leaves_the_others_applied()
    {
        var module = new FakePrivacyModule();
        var vm = Create(module);
        await vm.LoadAsync();
        await vm.ApplyAllAsync();
        Assert.Equal(3, module.Applied.Count);

        await vm.UndoAsync(vm.Items[0]);

        Assert.Equal(["p1", "p2"], module.Applied.Order());
        Assert.False(vm.Items[0].IsApplied);
        Assert.False(vm.Items[0].CanUndo);
        Assert.True(vm.Items[1].CanUndo);
    }

    [Fact]
    public async Task Undo_all_reverts_a_bulk_apply()
    {
        var module = new FakePrivacyModule();
        var vm = Create(module);
        await vm.LoadAsync();
        await vm.ApplyAllAsync();
        Assert.True(vm.UndoAllCommand.CanExecute(null));

        await vm.UndoAllAsync();

        Assert.Empty(module.Applied);
        Assert.Equal(0, vm.AppliedCount);
        Assert.Equal(3, vm.PendingCount);
        Assert.False(vm.UndoAllCommand.CanExecute(null));
    }

    [Fact]
    public async Task Applying_an_already_applied_item_does_nothing()
    {
        var module = new FakePrivacyModule();
        var vm = Create(module);
        await vm.LoadAsync();
        await vm.ApplyAsync(vm.Items[0]);

        await vm.ApplyAsync(vm.Items[0]);

        Assert.Equal(["p0"], module.Applied);
        Assert.False(vm.Items[0].ApplyCommand.CanExecute(null));
    }
}
