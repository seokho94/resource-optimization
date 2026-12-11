// 설계 근거: docs/design/modules.md 3.1절. 임시 파일·WER·썸네일 캐시 등 규칙(moduleId F-02). 사용자 범위는 UI·예약, 시스템 범위(시스템 TEMP·시스템 WER)는 상승 작업자에서만 지운다.
using Nimbus.Core.History;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.Cleanup;

[Module("F-02", "cleanup.temp", ModuleCategory.Cleanup, ElevationRequirement.Partial, RiskLevel.Low, RollbackKind.None, 110,
    Scopes = ScopeSupport.Both, AllowedHosts = HostKind.Ui | HostKind.Elevated | HostKind.Scheduled, Schedulable = true)]
public sealed class TempCleanupModule : FileCleanupModuleBase
{
    private readonly Func<CleanupRulesFile> _rules;

    public TempCleanupModule() : this(() => CleanupRuleCatalog.Current)
    {
    }

    internal TempCleanupModule(Func<CleanupRulesFile> rules) => _rules = rules;

    public override ModuleDescriptor Descriptor { get; } = new(
        "F-02", "cleanup.temp", ModuleCategory.Cleanup, ScopeSupport.Both, ElevationRequirement.Partial,
        RiskLevel.Low, RollbackKind.None, HostKind.Ui | HostKind.Elevated | HostKind.Scheduled, true, false,
        ModuleDescriptor.DefaultScanTimeout, 110);

    internal override Task<IReadOnlyList<CleanupTarget>> BuildTargetsAsync(ScanContext ctx, RootListings listings, CancellationToken ct) =>
        RuleTargets.BuildAsync(Descriptor.Id, _rules(), ctx, listings, ct);
}
