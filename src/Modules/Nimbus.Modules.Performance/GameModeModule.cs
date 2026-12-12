// 설계 근거: docs/design/modules.md 3.8절(F-26). HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled(DWORD). 값이 없으면 켜짐으로 해석한다.
// 적용은 선택 옵션 "enabled"(1 기본 / 0)대로 1·0을 쓴다. 롤백은 값이 없던 상태면 값을 삭제하고, 있었으면 원래 값을 되쓴다.
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Performance;

[Module("F-26", "performance.gameMode", ModuleCategory.Performance, ElevationRequirement.None, RiskLevel.Low, RollbackKind.Full, 820,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui)]
public sealed class GameModeModule : IOptimizationModule
{
    public const string SetOperation = "SetGameMode";
    public const string EnabledOption = "enabled";
    public const string ItemId = "gameMode.auto";
    private const string View = "64";
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private const string ValueName = "AutoGameModeEnabled";
    private const string RegDword = "REG_DWORD";

    private static readonly TargetRef Target = new()
    {
        Type = TargetType.RegistryValue, Hive = "HKCU", View = View, Key = GameBarKey, ValueName = ValueName,
    };

    public ModuleDescriptor Descriptor { get; } = new(
        "F-26", "performance.gameMode", ModuleCategory.Performance, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui, false, false,
        ModuleDescriptor.DefaultScanTimeout, 820);

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var current = ReadState(ctx.Registry);
        var item = new ScanItem(
            TargetId: ItemId,
            Target: Target,
            DisplayNameKey: new ResourceKey("performance.gameMode.item"),
            DisplayNameLiteral: "Game Mode",
            DescriptionId: null,
            Scope: ChangeScope.User,
            Risk: RiskLevel.Low,
            Rollback: RollbackKind.Full,
            DefaultSelected: !IsEnabled(current),
            Current: current,
            Proposed: StateOf(true),
            EstimatedBytes: null,
            ItemCount: 1,
            Badges: [],
            Fingerprint: Hash($"{current.Exists}|{current.Data}"),
            Details: new Dictionary<string, string> { ["enabled"] = IsEnabled(current) ? "1" : "0" });
        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, ScanStatus.Completed, [item], new ScanCoverage(0, false, null), []));
    }

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var wantOn = selection.Options.GetValueOrDefault(EnabledOption) != "0";
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (item.Current is not null && IsEnabled(item.Current) == wantOn)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F26.AlreadyApplied")); // 값 없음 = 켜짐이므로 켜기는 바꿀 것이 없다.
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, SetOperation, item.Target, item.Current,
                StateOf(wantOn), item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint + "|" + c.Desired?.Data)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            false, RestorePointRequirement.None, 0, scan.DefinitionsVersion));
    }

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(IsOurs(target) ? ReadState(ctx.Registry) : (TargetState?)null);

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change.Target, change.Scope, ctx))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadState(ctx.Registry);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change.Target, change.Scope, ctx) || change.Desired is null)
            return Task.FromResult(Failed(ErrorCodes.NotPermittedInHost));

        var current = ReadState(ctx.Registry);
        if (current == change.Desired)
            return Task.FromResult(new ApplyOutcome(true, current, null, 0, 1, 0, false, null)); // M-3: 멱등

        if (change.ExpectedBefore is not null && current != change.ExpectedBefore)
            return Task.FromResult(Failed(ErrorCodes.TargetChanged));

        try
        {
            ctx.RegistryWriter.SetValue("HKCU", View, GameBarKey, ValueName, RegDword, Convert.FromBase64String(change.Desired.Data ?? ""));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(Failed(ErrorCodes.AccessDenied));
        }

        return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!IsOurs(change.Target) || change.Desired is null)
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadState(ctx.Registry);
        return Task.FromResult(new VerifyOutcome(IsEnabled(now) == IsEnabled(change.Desired) ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null || !AllowedHere(target, token.Scope, ctx)
            || token.BeforeSha256 != BackupHash.Compute(request.Before.State)) // M-8
            return Task.FromResult(RollbackFailed(ErrorCodes.TokenMismatch));

        var current = ReadState(ctx.Registry);
        if (current == request.Before.State)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current != request.ExpectedAfter)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        try
        {
            if (request.Before.State.Exists == true)
                ctx.RegistryWriter.SetValue("HKCU", View, GameBarKey, ValueName, request.Before.State.Kind ?? RegDword,
                    Convert.FromBase64String(request.Before.State.Data ?? ""));
            else
                ctx.RegistryWriter.DeleteValue("HKCU", View, GameBarKey, ValueName); // 값이 없던 상태로 되돌린다(키는 지우지 않는다).
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(RollbackFailed(ErrorCodes.AccessDenied));
        }

        var after = ReadState(ctx.Registry);
        return Task.FromResult(after == request.Before.State
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static bool IsOurs(TargetRef t) =>
        t.Type == TargetType.RegistryValue && t.Hive == "HKCU" && t.View == View
        && string.Equals(t.Key, GameBarKey, StringComparison.OrdinalIgnoreCase)
        && string.Equals(t.ValueName, ValueName, StringComparison.OrdinalIgnoreCase);

    private static bool AllowedHere(TargetRef target, ChangeScope scope, MutationContext ctx) =>
        IsOurs(target) && scope == ChangeScope.User && ctx.Scope == ChangeScope.User && ctx.Host == HostKind.Ui;

    private static TargetState ReadState(IRegistryReader reg)
    {
        var v = reg.GetValue("HKCU", View, GameBarKey, ValueName);
        return v.Exists ? new TargetState { Exists = true, Kind = v.Kind, Data = Convert.ToBase64String(v.Bytes ?? []) } : new TargetState { Exists = false };
    }

    private static TargetState StateOf(bool on) =>
        new() { Exists = true, Kind = RegDword, Data = Convert.ToBase64String(BitConverter.GetBytes(on ? 1u : 0u)) };

    /// <summary>값이 없으면 켜짐. 값이 있으면 0일 때만 꺼짐.</summary>
    private static bool IsEnabled(TargetState state) =>
        state.Exists != true || state.Data != Convert.ToBase64String(BitConverter.GetBytes(0u));

    private static ApplyOutcome Failed(string code) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code));

    private static RollbackOutcome RollbackFailed(string code) => new(RollbackStatus.Failed, null, new ErrorInfo(code));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
