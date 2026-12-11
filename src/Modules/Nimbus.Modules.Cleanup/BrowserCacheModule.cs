// 설계 근거: docs/design/modules.md 3.1절. 브라우저 캐시(Chromium 계열·Firefox). 브라우저가 실행 중이면 해당 항목은 건너뛴다.
using Nimbus.Core.History;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.Cleanup;

[Module("F-05", "cleanup.browser", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 140,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui | HostKind.Scheduled, Schedulable = true)]
public sealed class BrowserCacheModule : FileCleanupModuleBase
{
    private readonly Func<CleanupRulesFile> _rules;

    public BrowserCacheModule() : this(() => CleanupRuleCatalog.Current)
    {
    }

    internal BrowserCacheModule(Func<CleanupRulesFile> rules) => _rules = rules;

    public override ModuleDescriptor Descriptor { get; } = new(
        "F-05", "cleanup.browser", ModuleCategory.Cleanup, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.None, HostKind.Ui | HostKind.Scheduled, true, false,
        ModuleDescriptor.DefaultScanTimeout, 140);

    internal override Task<IReadOnlyList<CleanupTarget>> BuildTargetsAsync(ScanContext ctx, RootListings listings, CancellationToken ct) =>
        RuleTargets.BuildAsync(Descriptor.Id, _rules(), ctx, listings, ct);
}
