// 설계 근거: docs/design/modules.md 3.4절(F-10). 매핑 표(registry-map 정의 파일)가 가리키는 HKCU 값만 '끔' 값으로 바꾼다.
// 값마다 PlannedChange 1개로 캡처·롤백하고, 설정 ID(privacy.*)는 Details로 묶어 보여 준다. HKLM은 읽기만 한다(정책 고정 확인).
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Privacy;

[Module("F-10", "privacy.recommended", ModuleCategory.Privacy, ElevationRequirement.None, RiskLevel.Low, RollbackKind.Full, 200,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui)]
public sealed class PrivacyModule : IOptimizationModule
{
    public const string SetOperation = "SetPrivacyValue";
    public const string UnmappedBuildIssue = "privacy.unmappedBuild";
    public const string OrgPolicyBadge = "orgPolicy";
    public const string AppliedBadge = "applied";
    private const string View = "64";
    private const string RegDword = "REG_DWORD";

    private readonly RegistryMapFile? _map;

    public PrivacyModule()
    {
    }

    /// <summary>테스트·호스트가 검증을 마친 매핑 표를 직접 줄 때 쓴다.</summary>
    internal PrivacyModule(RegistryMapFile map) => _map = map;

    private RegistryMapFile Map => _map ?? PrivacyMapCatalog.Current;

    public ModuleDescriptor Descriptor { get; } = new(
        "F-10", "privacy.recommended", ModuleCategory.Privacy, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui, false, false,
        ModuleDescriptor.DefaultScanTimeout, 200);

    // ---- Scan ----

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        var build = ParseBuild(ctx.Environment.OsBuild);
        foreach (var setting in Map.Settings)
        {
            ct.ThrowIfCancellationRequested();
            var entries = setting.Entries.Where(e => e.AppliesTo(build)).ToList();
            if (entries.Count == 0)
            {
                // 이 Windows 빌드에서는 값을 확인하지 못했다. 항목을 만들지 않고 안내만 남긴다(F-10 상세 4).
                issues.Add(new ScanIssue(UnmappedBuildIssue, new ResourceKey("privacy.issue.unmappedBuild"), setting.Id));
                continue;
            }

            var orgPolicy = (setting.PolicyKeys ?? []).Any(p => ctx.Registry.GetValue(p.Hive, View, p.Key, p.Value).Exists);
            var states = entries.Select(e => (Entry: e, Current: ReadState(ctx.Registry, e))).ToList();
            var allOff = states.All(s => IsOff(s.Current, s.Entry));
            foreach (var (entry, current) in states)
            {
                var off = IsOff(current, entry);
                var badges = new List<string>();
                if (orgPolicy) badges.Add(OrgPolicyBadge);
                if (off) badges.Add(AppliedBadge);
                items.Add(new ScanItem(
                    TargetId: TargetIdFor(setting, entry),
                    Target: TargetFor(entry),
                    DisplayNameKey: new ResourceKey("privacy.item"),
                    DisplayNameLiteral: setting.Text.En.Name,
                    DescriptionId: null,
                    Scope: ChangeScope.User,
                    Risk: RiskLevel.Low,
                    Rollback: RollbackKind.Full,
                    DefaultSelected: !orgPolicy && !allOff,
                    Current: current,
                    Proposed: off ? null : OffState(entry),
                    EstimatedBytes: null,
                    ItemCount: 1,
                    Badges: badges,
                    Fingerprint: Hash($"{setting.Id}|{setting.Revision}|{entry.Key}|{entry.Value}|{current.Exists}|{current.Data}"),
                    Details: new Dictionary<string, string>
                    {
                        ["settingId"] = setting.Id,
                        ["settingsUri"] = setting.SettingsUri,
                        ["verification"] = entry.Verification,
                        ["sourceUrl"] = entry.SourceUrl,
                        ["verifiedAt"] = entry.VerifiedAt,
                        ["name.ko"] = setting.Text.Ko.Name,
                        ["name.en"] = setting.Text.En.Name,
                        ["description.ko"] = setting.Text.Ko.Description,
                        ["description.en"] = setting.Text.En.Description,
                        ["loses.ko"] = setting.Text.Ko.Loses,
                        ["loses.en"] = setting.Text.En.Loses,
                    }));
            }
        }

        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, issues.Count == 0 ? ScanStatus.Completed : ScanStatus.Partial, items,
            new ScanCoverage(0, false, null), issues));
    }

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (item.Badges.Contains(OrgPolicyBadge))
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F10.OrgPolicy"));
                continue;
            }

            if (item.Proposed is null)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F10.AlreadyApplied"));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, SetOperation, item.Target, item.Current, item.Proposed,
                item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            false, RestorePointRequirement.None, 0, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(TryResolve(target, out var entry) ? ReadState(ctx.Registry, entry!) : (TargetState?)null);

    // ---- Capture / Apply / Verify / Rollback ----

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolveForHost(change.Target, change.Scope, ctx, out var entry, out _))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadState(ctx.Registry, entry!);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolveForHost(change.Target, change.Scope, ctx, out var entry, out var error))
            return Task.FromResult(Failed(error!));

        var current = ReadState(ctx.Registry, entry!);
        if (IsOff(current, entry!))
            return Task.FromResult(new ApplyOutcome(true, current, null, 0, 1, 0, false, null)); // M-3: 멱등

        if (change.ExpectedBefore is not null && current != change.ExpectedBefore)
            return Task.FromResult(Failed(new ErrorInfo(ErrorCodes.TargetChanged)));

        try
        {
            ctx.RegistryWriter.SetValue(entry!.Hive, View, entry.Key, entry.Value, RegDword, OffBytes(entry));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(Failed(new ErrorInfo(ErrorCodes.AccessDenied)));
        }

        return Task.FromResult(new ApplyOutcome(true, OffState(entry), null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolve(change.Target, out var entry))
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadState(ctx.Registry, entry!);
        return Task.FromResult(new VerifyOutcome(IsOff(now, entry!) ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null
            || !TryResolveForHost(target, token.Scope, ctx, out var entry, out _))
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.TokenMismatch)));

        // M-8: 호스트가 자기 저장소에서 읽은 변경 전 값과 토큰의 해시가 맞아야 한다.
        if (token.BeforeSha256 != BackupHash.Compute(request.Before.State))
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.TokenMismatch)));

        var current = ReadState(ctx.Registry, entry!);
        if (current == request.Before.State)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current != request.ExpectedAfter)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        try
        {
            if (request.Before.State.Exists == true)
                ctx.RegistryWriter.SetValue(entry!.Hive, View, entry.Key, entry.Value,
                    request.Before.State.Kind ?? RegDword, Convert.FromBase64String(request.Before.State.Data ?? ""));
            else
                ctx.RegistryWriter.DeleteValue(entry!.Hive, View, entry.Key, entry.Value); // 키는 지우지 않는다.
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.AccessDenied)));
        }

        var after = ReadState(ctx.Registry, entry);
        return Task.FromResult(after == request.Before.State
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static string TargetIdFor(RegistryMapSetting setting, RegistryMapEntry entry) => $"{setting.Id}:{entry.Value}";

    private static TargetRef TargetFor(RegistryMapEntry entry) => new()
    {
        Type = TargetType.RegistryValue, Hive = entry.Hive, View = View, Key = entry.Key, ValueName = entry.Value,
    };

    /// <summary>대상이 매핑 표에 있는 값인지 확인한다. 표에 없으면 거부한다(HKCU 값만 다룬다).</summary>
    private bool TryResolve(TargetRef target, out RegistryMapEntry? entry)
    {
        entry = null;
        if (target.Type != TargetType.RegistryValue || target.Hive != "HKCU" || target.Key is null
            || string.IsNullOrEmpty(target.ValueName) || target.View != View)
            return false;

        entry = Map.Settings.SelectMany(s => s.Entries).FirstOrDefault(e =>
            string.Equals(e.Key, target.Key, StringComparison.OrdinalIgnoreCase)
            && string.Equals(e.Value, target.ValueName, StringComparison.OrdinalIgnoreCase));
        return entry is not null;
    }

    private bool TryResolveForHost(TargetRef target, ChangeScope scope, MutationContext ctx, out RegistryMapEntry? entry, out ErrorInfo? error)
    {
        error = null;
        if (!TryResolve(target, out entry) || scope != ChangeScope.User || ctx.Scope != ChangeScope.User || ctx.Host != HostKind.Ui)
            error = new ErrorInfo(ErrorCodes.NotPermittedInHost);
        return error is null;
    }

    private static TargetState ReadState(IRegistryReader reg, RegistryMapEntry entry)
    {
        var v = reg.GetValue(entry.Hive, View, entry.Key, entry.Value);
        return v.Exists ? new TargetState { Exists = true, Kind = v.Kind, Data = Convert.ToBase64String(v.Bytes ?? []) } : new TargetState { Exists = false };
    }

    private static byte[] OffBytes(RegistryMapEntry entry) => BitConverter.GetBytes((uint)entry.Off);

    private static TargetState OffState(RegistryMapEntry entry) => new() { Exists = true, Kind = RegDword, Data = Convert.ToBase64String(OffBytes(entry)) };

    /// <summary>값이 있고 DWORD '끔' 값과 같을 때만 끔으로 본다(값 없음 = 기본값 = 켜짐).</summary>
    private static bool IsOff(TargetState state, RegistryMapEntry entry) =>
        state.Exists == true && state.Kind == RegDword && state.Data == Convert.ToBase64String(OffBytes(entry));

    /// <summary>"26200.0" 같은 빌드 문자열에서 빌드 번호만 읽는다. 읽지 못하면 0(어떤 항목에도 맞지 않음).</summary>
    internal static int ParseBuild(string osBuild)
    {
        var head = osBuild.Split('.')[0];
        return int.TryParse(head, out var build) ? build : 0;
    }

    private static ApplyOutcome Failed(ErrorInfo error) => new(false, null, null, 0, 0, 0, false, error);

    private static RollbackOutcome RollbackFailed(ErrorInfo error) => new(RollbackStatus.Failed, null, error);

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
