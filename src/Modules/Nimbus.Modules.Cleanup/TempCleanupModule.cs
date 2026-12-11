// 설계 근거: docs/design/modules.md 3.1절. 사용자 임시 파일·WER·썸네일 캐시 등 규칙(moduleId F-02) 중 사용자 범위. 시스템 범위 규칙은 상승 작업자(후속 작업) 몫이라 다루지 않는다.
using Nimbus.Core.History;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.Cleanup;

[Module("F-02", "cleanup.temp", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 110,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui | HostKind.Scheduled, Schedulable = true)]
public sealed class TempCleanupModule : FileCleanupModuleBase
{
    private readonly Func<CleanupRulesFile> _rules;

    public TempCleanupModule() : this(() => CleanupRuleCatalog.Current)
    {
    }

    internal TempCleanupModule(Func<CleanupRulesFile> rules) => _rules = rules;

    public override ModuleDescriptor Descriptor { get; } = new(
        "F-02", "cleanup.temp", ModuleCategory.Cleanup, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.None, HostKind.Ui | HostKind.Scheduled, true, false,
        ModuleDescriptor.DefaultScanTimeout, 110);

    internal override Task<IReadOnlyList<CleanupTarget>> BuildTargetsAsync(ScanContext ctx, RootListings listings, CancellationToken ct) =>
        RuleTargets.BuildAsync(Descriptor.Id, _rules(), ctx, listings, ct);
}
