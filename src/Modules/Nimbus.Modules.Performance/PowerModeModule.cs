// 설계 근거: docs/design/modules.md 3.8절(F-24). 전원 모드·구성표 전환.
// S3 기기: 기본 구성표 3개(균형 조정·고성능·절전) 사이에서만 PowerSetActiveScheme으로 전환한다.
// Modern Standby 기기: 오버레이만 전환한다. 구성표 생성·복제·PowerWrite*ValueIndex는 IPowerSettings에 없어 호출할 수 없다.
// 오버레이 API는 비공개라 실패할 수 있다. 그때는 변경 없이 ms-settings:powersleep 안내를 ErrorInfo.DetailCode로 돌려준다.
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Performance;

[Module("F-24", "performance.powerMode", ModuleCategory.Performance, ElevationRequirement.None, RiskLevel.Low, RollbackKind.Full, 830,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui)]
public sealed class PowerModeModule : IOptimizationModule
{
    public const string SetOperation = "SetPowerMode";
    public const string ModeOption = "mode";
    public const string ItemId = "power.mode";
    public const string SchemeKey = "Scheme";
    public const string OverlayKey = "Overlay";
    public const string VendorAppBadge = "vendorPowerApp";
    public const string ModernStandbyBadge = "modernStandby";
    public const string SettingsFallbackUri = "ms-settings:powersleep";
    public const string SchemeKind = "scheme";
    public const string OverlayKind = "overlay";

    /// <summary>모드 이름 → 기본 구성표 GUID(S3). 균형 조정·고성능·절전.</summary>
    public static IReadOnlyDictionary<string, Guid> SchemeGuids { get; } = new Dictionary<string, Guid>
    {
        ["balanced"] = new("381b4222-f694-41f0-9685-ff5bb260df2e"),
        ["highPerformance"] = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"),
        ["powerSaver"] = new("a1841308-3541-4fab-bc81-f71556f20b4a"),
    };

    /// <summary>모드 이름 → 오버레이 GUID(Modern Standby). [가정] Windows 11 전원 모드 슬라이더 값. 실기기에서 확인한다.</summary>
    public static IReadOnlyDictionary<string, Guid> OverlayGuids { get; } = new Dictionary<string, Guid>
    {
        ["balanced"] = Guid.Empty,
        ["highPerformance"] = new("ded574b5-45a0-4f42-8737-46345c09c238"),
        ["powerSaver"] = new("961cc777-2547-4f9d-8174-7d86181b8a7a"),
    };

    /// <summary>제조사 전원 앱 프로세스 기본 목록(실행 파일 이름). 정의 파일이 연결되면 그 목록으로 바꾼다.</summary>
    public static IReadOnlyList<string> DefaultVendorProcesses { get; } =
    [
        "LenovoVantage.exe", "ArmouryCrate.UserSessionHelper.exe", "MyASUS.exe", "OmenCommandCenterBackground.exe",
        "SupportAssistAgent.exe", "DellOptimizer.exe", "HPSupportAssistant.exe", "MSI Center.exe", "AcerCareCenter.exe",
    ];

    public ModuleDescriptor Descriptor { get; } = new(
        "F-24", "performance.powerMode", ModuleCategory.Performance, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui, false, false,
        ModuleDescriptor.DefaultScanTimeout, 830);

    // ---- Scan ----

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var modern = ctx.Power.IsModernStandby();
        var target = TargetFor(modern);
        var current = ReadState(modern, ctx);
        var badges = new List<string>();
        if (modern) badges.Add(ModernStandbyBadge);
        if (DefaultVendorProcesses.Any(ctx.Processes.IsRunning)) badges.Add(VendorAppBadge);

        var issues = new List<ScanIssue>();
        if (modern && ctx.Power.GetOverlay() is null)
            issues.Add(new ScanIssue("F24.OverlayUnavailable", new ResourceKey("performance.power.issue.overlayUnavailable"), ItemId));

        var item = new ScanItem(
            TargetId: ItemId,
            Target: target,
            DisplayNameKey: new ResourceKey("performance.power.item"),
            DisplayNameLiteral: "Power mode",
            DescriptionId: null,
            Scope: ChangeScope.User,
            Risk: RiskLevel.Low,
            Rollback: RollbackKind.Full,
            DefaultSelected: false, // 사용자가 모드를 고른다.
            Current: current,
            Proposed: StateOf(modern, "balanced"),
            EstimatedBytes: null,
            ItemCount: 1,
            Badges: badges,
            Fingerprint: Hash($"{modern}|{current.Exists}|{current.Data}"),
            Details: new Dictionary<string, string> { ["modernStandby"] = modern ? "1" : "0", ["settingsUri"] = SettingsFallbackUri });
        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, ScanStatus.Completed, [item], new ScanCoverage(0, false, null), issues));
    }

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var mode = selection.Options.GetValueOrDefault(ModeOption) ?? "balanced";
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            var modern = item.Target.Key == OverlayKey;
            if (!SchemeGuids.ContainsKey(mode))
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F24.UnknownMode"));
                continue;
            }

            var desired = StateOf(modern, mode);
            if (item.Current == desired)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F24.AlreadyApplied"));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, SetOperation, item.Target, item.Current,
                desired, item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint,
                new Dictionary<string, string> { [ModeOption] = mode }));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint + "|" + c.Desired?.Data)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            false, RestorePointRequirement.None, 0, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(IsOurs(target) ? ReadState(target.Key == OverlayKey, ctx) : (TargetState?)null);

    // ---- Capture / Apply / Verify / Rollback ----

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change.Target, change.Scope, ctx))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadState(change.Target.Key == OverlayKey, ctx);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change.Target, change.Scope, ctx) || change.Desired is null || !TryGuid(change.Desired, out var desired))
            return Task.FromResult(Failed(ErrorCodes.NotPermittedInHost));

        var modern = change.Target.Key == OverlayKey;
        var current = ReadState(modern, ctx);
        if (current == change.Desired)
            return Task.FromResult(new ApplyOutcome(true, current, null, 0, 1, 0, false, null)); // M-3: 멱등

        if (change.ExpectedBefore is not null && current != change.ExpectedBefore)
            return Task.FromResult(Failed(ErrorCodes.TargetChanged));

        if (!Write(modern, desired, ctx, out var error))
            return Task.FromResult(Failed(error!));

        return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!IsOurs(change.Target) || change.Desired is null)
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadState(change.Target.Key == OverlayKey, ctx);
        return Task.FromResult(new VerifyOutcome(now == change.Desired ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null || !AllowedHere(target, token.Scope, ctx)
            || token.BeforeSha256 != BackupHash.Compute(request.Before.State) // M-8
            || !TryGuid(request.Before.State, out var before))
            return Task.FromResult(RollbackFailed(ErrorCodes.TokenMismatch));

        var modern = target.Key == OverlayKey;
        var current = ReadState(modern, ctx);
        if (current == request.Before.State)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current != request.ExpectedAfter)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        if (!Write(modern, before, ctx, out var error))
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(error!, DetailCode: modern ? SettingsFallbackUri : null)));

        var after = ReadState(modern, ctx);
        return Task.FromResult(after == request.Before.State
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static TargetRef TargetFor(bool modern) => new() { Type = TargetType.PowerScheme, Key = modern ? OverlayKey : SchemeKey };

    private static bool IsOurs(TargetRef t) => t.Type == TargetType.PowerScheme && t.Key is SchemeKey or OverlayKey;

    private static bool AllowedHere(TargetRef target, ChangeScope scope, MutationContext ctx) =>
        IsOurs(target) && scope == ChangeScope.User && ctx.Scope == ChangeScope.User && ctx.Host == HostKind.Ui;

    private static TargetState ReadState(bool modern, ScanContext ctx)
    {
        if (!modern)
            return new TargetState { Exists = true, Kind = SchemeKind, Data = ctx.Power.GetActiveScheme().ToString() };

        return ctx.Power.GetOverlay() is { } overlay
            ? new TargetState { Exists = true, Kind = OverlayKind, Data = overlay.ToString() }
            : new TargetState { Exists = false };
    }

    private static TargetState StateOf(bool modern, string mode) => new()
    {
        Exists = true,
        Kind = modern ? OverlayKind : SchemeKind,
        Data = (modern ? OverlayGuids : SchemeGuids)[mode].ToString(),
    };

    private static bool TryGuid(TargetState state, out Guid guid)
    {
        guid = default;
        return state.Exists == true && state.Kind is SchemeKind or OverlayKind && Guid.TryParse(state.Data, out guid);
    }

    /// <summary>쓴다. S3는 열거된 구성표에 있을 때만 전환하고, 오버레이는 API 실패 시 안내 오류를 돌려준다.</summary>
    private static bool Write(bool modern, Guid guid, MutationContext ctx, out string? error)
    {
        error = null;
        try
        {
            if (modern)
            {
                if (ctx.Power.TrySetOverlay(guid)) return true;
                error = ErrorCodes.Precondition; // 비공개 API 실패. 호출자가 설정 앱 안내를 붙인다.
                return false;
            }

            if (!ctx.Power.EnumerateSchemes().Contains(guid))
            {
                error = ErrorCodes.TargetGone;
                return false;
            }

            ctx.Power.SetActiveScheme(guid);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            error = ErrorCodes.AccessDenied;
            return false;
        }
    }

    private static ApplyOutcome Failed(string code) =>
        new(false, null, null, 0, 0, 0, false, new ErrorInfo(code, DetailCode: code == ErrorCodes.Precondition ? SettingsFallbackUri : null));

    private static RollbackOutcome RollbackFailed(string code) => new(RollbackStatus.Failed, null, new ErrorInfo(code));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
