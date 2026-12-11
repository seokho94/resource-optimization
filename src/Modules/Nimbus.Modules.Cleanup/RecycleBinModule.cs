// 설계 근거: docs/design/modules.md 3.1절. 휴지통 비우기(경과분/전체). 전체 항목이 Medium이라 모듈 위험도는 Medium이고, 기술자 불변식(Schedulable은 Low)에 따라 예약 대상에서 뺀다.
using Nimbus.Core.History;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Cleanup;

[Module("F-04", "cleanup.recyclebin", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Medium, RollbackKind.None, 130,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui | HostKind.Scheduled, Schedulable = false)]
public sealed class RecycleBinModule : FileCleanupModuleBase
{
    private readonly Func<CleanupRulesFile> _rules;

    public RecycleBinModule() : this(() => CleanupRuleCatalog.Current)
    {
    }

    internal RecycleBinModule(Func<CleanupRulesFile> rules) => _rules = rules;

    public override ModuleDescriptor Descriptor { get; } = new(
        "F-04", "cleanup.recyclebin", ModuleCategory.Cleanup, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Medium, RollbackKind.None, HostKind.Ui | HostKind.Scheduled, false, false,
        ModuleDescriptor.DefaultScanTimeout, 130);

    internal override Task<IReadOnlyList<CleanupTarget>> BuildTargetsAsync(ScanContext ctx, RootListings listings, CancellationToken ct) =>
        Task.FromResult(RecycleBinTargets.Build());

    internal override IReadOnlyDictionary<string, string> PlanParameters(PreviewContext ctx) =>
        new Dictionary<string, string> { [MinAgeParameter] = ctx.Settings.RecycleBinMinAgeDays.ToString(System.Globalization.CultureInfo.InvariantCulture) };
}
