using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Testing.Fakes.Tests;

/// <summary>
/// 템플릿 검증용 더미 모듈. 레지스트리 값 하나와 temp 루트의 파일 하나를 바꾼다.
/// 실제 모듈 테스트(T13)는 이 파일을 본보기로 ModuleRoundTripTests를 상속한다.
/// </summary>
public sealed class DummyModule : IOptimizationModule
{
    private const string Hive = "HKCU", View = "64", Key = @"Software\Dummy", Name = "Enabled";
    private static readonly TargetRef Ref = new() { Type = TargetType.RegistryValue, Hive = Hive, View = View, Key = Key, ValueName = Name };

    public ModuleDescriptor Descriptor { get; } = new(
        "F-99", "dummy.value", ModuleCategory.Privacy, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Scheduled, true, false,
        ModuleDescriptor.DefaultScanTimeout, 200);

    private static TargetState State(RegValue v) =>
        new() { Exists = v.Exists, Kind = v.Kind, Data = v.Bytes is null ? null : Convert.ToBase64String(v.Bytes) };

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = new ScanItem("dummy:1", Ref, new ResourceKey("dummy.name"), null, null, ChangeScope.User, RiskLevel.Low,
            RollbackKind.Full, true, State(ctx.Registry.GetValue(Hive, View, Key, Name)),
            new TargetState { Exists = true, Kind = "REG_BINARY", Data = "AQ==" }, null, 1, [], "fp-1");
        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, ScanStatus.Completed, [item], new ScanCoverage(0, false, null), []));
    }

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId))
            .Select((i, n) => new PlannedChange($"i-{n + 1:D4}", Descriptor.Id, "SetValue", i.Target, i.Current, i.Proposed,
                i.Scope, i.Risk, i.Rollback, PolicyDecision.Allowed, i.Fingerprint, new Dictionary<string, string>()))
            .ToArray();
        return ValueTask.FromResult(new ChangeSet("cs-1", Descriptor.Id, changes, [], "hash", false,
            RestorePointRequirement.Attempt, 0, scan.DefinitionsVersion));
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
            ctx.RegistryWriter.SetValue(Hive, View, Key, Name, request.Before.State.Kind!, Convert.FromBase64String(request.Before.State.Data!));
        else
            ctx.RegistryWriter.DeleteValue(Hive, View, Key, Name);
        return Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
    }
}

/// <summary>값이 이미 있는 경우(덮어쓰기 후 원래 값 복원).</summary>
public class DummyModuleExistingValueRoundTripTests : ModuleRoundTripTests<DummyModule>
{
    protected override DummyModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) =>
        env.Registry.Seed("HKCU", "64", @"Software\Dummy", "Enabled", "REG_BINARY", [0]);
}

/// <summary>값이 없는 경우(생성 후 삭제로 복원).</summary>
public class DummyModuleMissingValueRoundTripTests : ModuleRoundTripTests<DummyModule>
{
    protected override DummyModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) =>
        env.Registry.Seed("HKLM", "32", @"Software\Unrelated", "Other", "REG_SZ", [5]);
}
