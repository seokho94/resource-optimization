using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Generators.Tests;

/// <summary>샘플·스니펫 모듈용 기반 클래스. 단계 메서드는 쓰지 않는다.</summary>
public abstract class SampleModuleBase : IOptimizationModule
{
    public abstract ModuleDescriptor Descriptor { get; }

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) => throw new NotSupportedException();
}

/// <summary>설정 변경형: Scheduled 호스트가 AllowedHosts에 있어도 Schedulable이 아니므로 제외되어야 한다.</summary>
[Module("F-90", "sample.settings", ModuleCategory.Privacy, ElevationRequirement.Partial, RiskLevel.Medium, RollbackKind.Full, 200,
    AllowedHosts = HostKind.Ui | HostKind.Elevated | HostKind.Scheduled)]
public sealed class SampleSettingsModule : SampleModuleBase
{
    public override ModuleDescriptor Descriptor { get; } = new(
        "F-90", "sample.settings", ModuleCategory.Privacy, ScopeSupport.Both, ElevationRequirement.Partial,
        RiskLevel.Medium, RollbackKind.Full, HostKind.Ui | HostKind.Elevated | HostKind.Scheduled,
        false, false, TimeSpan.FromSeconds(60), 200);
}

/// <summary>삭제형 '하': 예약 실행 허용.</summary>
[Module("F-91", "sample.cleanup", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 100,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui | HostKind.Scheduled, Schedulable = true, ScanTimeoutSeconds = 30)]
public sealed class SampleCleanupModule : SampleModuleBase
{
    public override ModuleDescriptor Descriptor { get; } = new(
        "F-91", "sample.cleanup", ModuleCategory.Cleanup, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.None, HostKind.Ui | HostKind.Scheduled,
        true, false, TimeSpan.FromSeconds(30), 100);
}
