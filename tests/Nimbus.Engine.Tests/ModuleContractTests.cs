using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Xunit;

namespace Nimbus.Engine.Tests;

/// <summary>레지스트리 값 하나를 바꾸는 더미 모듈. 전 단계(Scan→Plan→Capture→Apply→Verify→Rollback)를 구현한다.</summary>
internal sealed class DummyModule : IOptimizationModule
{
    private const string Hive = "HKCU", View = "64", Key = @"Software\Dummy", Name = "Enabled";
    private static readonly TargetRef Ref = new() { Type = TargetType.RegistryValue, Hive = Hive, View = View, Key = Key, ValueName = Name };

    public ModuleDescriptor Descriptor { get; } = new(
        "F-99", "dummy.value", ModuleCategory.Privacy, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Scheduled, true, false,
        ModuleDescriptor.DefaultScanTimeout, 200);

    private static TargetState State(RegValue v) => new() { Exists = v.Exists, Kind = v.Kind, Data = v.Bytes is null ? null : Convert.ToBase64String(v.Bytes) };

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ctx.Progress.Report(new ScanProgress(Descriptor.Id, 0, 1, null));
        var cur = State(ctx.Registry.GetValue(Hive, View, Key, Name));
        var item = new ScanItem("dummy:1", Ref, new ResourceKey("dummy.name"), null, null, ChangeScope.User, RiskLevel.Low,
            RollbackKind.Full, true, cur, new TargetState { Exists = true, Kind = "REG_BINARY", Data = "AQ==" }, null, 1, [], "fp-1");
        ctx.Progress.Report(new ScanProgress(Descriptor.Id, 1, 1, null));
        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, ScanStatus.Completed, [item], new ScanCoverage(0, false, null), []));
    }

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied) { excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L1")); continue; }
            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, "SetValue", item.Target, item.Current, item.Proposed,
                item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }
        return ValueTask.FromResult(new ChangeSet("cs-1", Descriptor.Id, changes, excluded, "hash", false, RestorePointRequirement.Attempt, 0, scan.DefinitionsVersion));
    }

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult<TargetState?>(State(ctx.Registry.GetValue(Hive, View, Key, Name)));

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) =>
        Task.FromResult(new BackupRecord(State(ctx.Registry.GetValue(Hive, View, Key, Name)), [], ctx.Clock.UtcNow, "sha"));

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        ctx.RegistryWriter.SetValue(Hive, View, Key, Name, "REG_BINARY", [1]);
        return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        var now = State(ctx.Registry.GetValue(Hive, View, Key, Name));
        return Task.FromResult(new VerifyOutcome(now == change.Desired ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        if (request.Before.State.Exists == true)
            ctx.RegistryWriter.SetValue(Hive, View, Key, Name, "REG_BINARY", Convert.FromBase64String(request.Before.State.Data!));
        else
            ctx.RegistryWriter.DeleteValue(Hive, View, Key, Name);
        return Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
    }
}

public class ModuleContractTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AllStages_RoundTrip_RestoresOriginalState()
    {
        IOptimizationModule module = new DummyModule();
        var clock = new FakeClock(T0);
        var reg = new FakeRegistry(new RecordingWrites());
        var writes = new RecordingWrites();
        var progress = new List<ScanProgress>();
        var scanCtx = TestContexts.Scan(clock, reg, progress);
        var mutCtx = TestContexts.Mutation(clock, reg, writes, progress);

        var scan = await module.ScanAsync(scanCtx, CancellationToken.None);
        Assert.Equal(ScanStatus.Completed, scan.Status);
        Assert.Equal(2, progress.Count);

        var plan = await module.PreviewAsync(scan, new Selection(["dummy:1"], new Dictionary<string, string>(), SelectionSource.Manual),
            TestContexts.Preview(clock), CancellationToken.None);
        var change = Assert.Single(plan.Changes);

        var before = await module.CaptureAsync(change, mutCtx, CancellationToken.None);
        Assert.False(before.State.Exists.GetValueOrDefault(true));

        var applied = await module.ApplyAsync(change, mutCtx, CancellationToken.None);
        Assert.True(applied.Success);
        // 멱등(M-3)
        Assert.True((await module.ApplyAsync(change, mutCtx, CancellationToken.None)).Success);

        var verified = await module.VerifyAsync(change, before, mutCtx, CancellationToken.None);
        Assert.Equal(VerifyStatus.Matched, verified.Status);

        var token = new RollbackToken("s-1", change.ItemId, module.Id, ChangeScope.User, "k", before.Sha256, RollbackKind.Full, clock.UtcNow);
        var rb = await module.RollbackAsync(new RollbackRequest(token, before, verified.Observed, ConflictResolution.StopOnConflict, "s-2"), mutCtx, CancellationToken.None);
        Assert.Equal(RollbackStatus.RolledBack, rb.Status);

        var after = await module.ReadStateAsync(change.Target, scanCtx, CancellationToken.None);
        Assert.False(after!.Exists.GetValueOrDefault(true));
    }

    [Fact]
    public async Task Scan_And_ReadState_DoNotWrite()
    {
        var module = new DummyModule();
        var log = new RecordingWrites();
        var reg = new FakeRegistry(log);
        var ctx = TestContexts.Scan(new FakeClock(T0), reg, []);
        var scan = await module.ScanAsync(ctx, CancellationToken.None);
        await module.ReadStateAsync(scan.Items[0].Target, ctx, CancellationToken.None);
        Assert.Empty(log.Calls);
    }

    [Fact]
    public async Task Scan_HonorsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            new DummyModule().ScanAsync(TestContexts.Scan(new FakeClock(T0), new FakeRegistry(new RecordingWrites()), []), cts.Token));
    }

    [Fact]
    public void Descriptor_Validation()
    {
        Assert.Null(new DummyModule().Descriptor.Validate());
        var bad = new DummyModule().Descriptor with { MaxRisk = RiskLevel.Medium };
        Assert.NotNull(bad.Validate());
        Assert.True(new DummyModule().Descriptor.IsAllowedOn(HostKind.Scheduled));
        Assert.False(new DummyModule().Descriptor.IsAllowedOn(HostKind.Elevated));
    }

    [Fact]
    public void Interface_Members_MapOneToOneToDocumentedStages()
    {
        // modules.md 1.2절: 5개 단계 메서드 + ReadState + Scan. 파생 편의 멤버(Id 등)는 기본 구현.
        var methods = typeof(IOptimizationModule).GetMethods().Where(m => m.IsAbstract).Select(m => m.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["ApplyAsync", "CaptureAsync", "PreviewAsync", "ReadStateAsync", "RollbackAsync", "ScanAsync", "VerifyAsync", "get_Descriptor"], methods);
    }

    [Fact]
    public void ReadContext_HasNoWriters_PreviewContext_HasNoOsObjects()
    {
        Assert.DoesNotContain(typeof(ScanContext).GetProperties(), p => p.PropertyType.Name.EndsWith("Writer") || p.PropertyType.Name == "IServiceController");
        Assert.All(typeof(PreviewContext).GetProperties(), p =>
            Assert.Contains(p.PropertyType, new[] { typeof(PolicyContext), typeof(UserSettings), typeof(IClock) }));
    }

    [Fact]
    public void Engine_DoesNotReferencePlatformWindows()
    {
        var refs = typeof(IOptimizationModule).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.DoesNotContain("Nimbus.Platform.Windows", refs);
    }
}
