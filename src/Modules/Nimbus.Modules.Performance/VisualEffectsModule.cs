// 설계 근거: docs/design/modules.md 3.8절(F-25). 프리셋(기본·균형·성능 우선)의 항목별 목표 값을 PlannedChange 1개씩으로 쓴다.
// SPI 값은 ISystemParameters(SPIF_UPDATEINIFILE | SPIF_SENDCHANGE), 투명 효과는 HKCU Personalize\EnableTransparency(DWORD, 값 없음 = 켬).
// 글꼴 다듬기와 UserPreferencesMask 직접 쓰기는 이 모듈에도 어디에도 없다(Architecture 테스트가 소스에서 막는다).
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Performance;

[Module("F-25", "performance.visualEffects", ModuleCategory.Performance, ElevationRequirement.None, RiskLevel.Low, RollbackKind.Full, 810,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui)]
public sealed class VisualEffectsModule : IOptimizationModule
{
    public const string SetOperation = "SetVisualEffect";
    public const string RemoteSessionBadge = "remoteSession";
    public const string PresetOption = VisualEffectsPresets.PresetOption;
    public const string PolicyKey = "VisualEffects";

    internal const string SpiKind = "spi";
    private const string View = "64";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string TransparencyValue = "EnableTransparency";
    private const string RegDword = "REG_DWORD";

    public ModuleDescriptor Descriptor { get; } = new(
        "F-25", "performance.visualEffects", ModuleCategory.Performance, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui, false, false,
        ModuleDescriptor.DefaultScanTimeout, 810);

    // ---- Scan ----

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var remote = ctx.SystemParameters.IsRemoteSession();
        var balanced = VisualEffectsPresets.Definition(VisualEffectsPreset.Balanced);
        var items = new List<ScanItem>();
        foreach (var setting in VisualEffectsPresets.Settings)
        {
            ct.ThrowIfCancellationRequested();
            var current = ReadState(setting, ctx);
            var proposedOn = balanced[setting.Id];
            items.Add(new ScanItem(
                TargetId: setting.Id,
                Target: TargetFor(setting),
                DisplayNameKey: new ResourceKey("performance.visualEffects.item"),
                DisplayNameLiteral: setting.Id,
                DescriptionId: null,
                Scope: ChangeScope.User,
                Risk: RiskLevel.Low,
                Rollback: RollbackKind.Full,
                DefaultSelected: IsOn(current) != proposedOn,
                Current: current,
                Proposed: StateOf(setting, proposedOn),
                EstimatedBytes: null,
                ItemCount: 1,
                Badges: remote ? [RemoteSessionBadge] : [],
                Fingerprint: Hash($"{setting.Id}|{current.Exists}|{current.Data}"),
                Details: new Dictionary<string, string> { ["settingId"] = setting.Id }));
        }

        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, ScanStatus.Completed, items, new ScanCoverage(0, false, null), []));
    }

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var preset = VisualEffectsPresets.Parse(selection.Options.GetValueOrDefault(PresetOption));
        var definition = VisualEffectsPresets.Definition(preset);
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            var setting = VisualEffectsPresets.Settings.FirstOrDefault(s => s.Id == item.TargetId);
            if (setting is null)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F25.UnknownSetting"));
                continue;
            }

            var wantOn = definition[setting.Id];
            if (item.Current is not null && IsOn(item.Current) == wantOn)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F25.AlreadyApplied"));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, SetOperation, item.Target, item.Current,
                StateOf(setting, wantOn), item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint,
                new Dictionary<string, string> { ["preset"] = preset.ToString() }));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint + "|" + c.Desired?.Data)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            false, RestorePointRequirement.None, 0, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(TryResolve(target, out var setting) ? ReadState(setting!, ctx) : (TargetState?)null);

    // ---- Capture / Apply / Verify / Rollback ----

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolveForHost(change.Target, change.Scope, ctx, out var setting))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadState(setting!, ctx);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolveForHost(change.Target, change.Scope, ctx, out var setting) || change.Desired is null)
            return Task.FromResult(Failed(ErrorCodes.NotPermittedInHost));

        var current = ReadState(setting!, ctx);
        if (IsOn(current) == IsOn(change.Desired) && current.Exists == true)
            return Task.FromResult(new ApplyOutcome(true, current, null, 0, 1, 0, false, null)); // M-3: 멱등

        if (change.ExpectedBefore is not null && current != change.ExpectedBefore)
            return Task.FromResult(Failed(ErrorCodes.TargetChanged));

        try
        {
            Write(setting!, IsOn(change.Desired), ctx);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(Failed(ErrorCodes.AccessDenied));
        }

        return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolve(change.Target, out var setting) || change.Desired is null)
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadState(setting!, ctx);
        return Task.FromResult(new VerifyOutcome(IsOn(now) == IsOn(change.Desired) ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null
            || !TryResolveForHost(target, token.Scope, ctx, out var setting)
            || token.BeforeSha256 != BackupHash.Compute(request.Before.State)) // M-8
            return Task.FromResult(RollbackFailed(ErrorCodes.TokenMismatch));

        var current = ReadState(setting!, ctx);
        if (current == request.Before.State)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current != request.ExpectedAfter)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        try
        {
            if (setting!.Spi is { } kind)
                ctx.SystemParameters.Set(kind, IsOn(request.Before.State));
            else if (request.Before.State.Exists == true)
                ctx.RegistryWriter.SetValue("HKCU", View, PersonalizeKey, TransparencyValue, request.Before.State.Kind ?? RegDword,
                    Convert.FromBase64String(request.Before.State.Data ?? ""));
            else
                ctx.RegistryWriter.DeleteValue("HKCU", View, PersonalizeKey, TransparencyValue); // 값이 없던 상태로 되돌린다.
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(RollbackFailed(ErrorCodes.AccessDenied));
        }

        var after = ReadState(setting, ctx);
        return Task.FromResult(after == request.Before.State
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static TargetRef TargetFor(VisualEffectSetting setting) => setting.Spi is not null
        ? new TargetRef { Type = TargetType.SystemParameter, Key = PolicyKey, ValueName = setting.Id }
        : new TargetRef { Type = TargetType.RegistryValue, Hive = "HKCU", View = View, Key = PersonalizeKey, ValueName = TransparencyValue };

    private static bool TryResolve(TargetRef target, out VisualEffectSetting? setting)
    {
        setting = target.Type switch
        {
            TargetType.SystemParameter when target.Key == PolicyKey =>
                VisualEffectsPresets.Settings.FirstOrDefault(s => s.Spi is not null && s.Id == target.ValueName),
            TargetType.RegistryValue when target.Hive == "HKCU" && target.View == View
                && string.Equals(target.Key, PersonalizeKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(target.ValueName, TransparencyValue, StringComparison.OrdinalIgnoreCase) =>
                VisualEffectsPresets.Settings.First(s => s.Spi is null),
            _ => null,
        };
        return setting is not null;
    }

    private static bool TryResolveForHost(TargetRef target, ChangeScope scope, MutationContext ctx, out VisualEffectSetting? setting) =>
        TryResolve(target, out setting) && scope == ChangeScope.User && ctx.Scope == ChangeScope.User && ctx.Host == HostKind.Ui;

    private static TargetState ReadState(VisualEffectSetting setting, ScanContext ctx)
    {
        if (setting.Spi is { } kind)
            return StateOf(setting, ctx.SystemParameters.Get(kind));

        var v = ctx.Registry.GetValue("HKCU", View, PersonalizeKey, TransparencyValue);
        return v.Exists ? new TargetState { Exists = true, Kind = v.Kind, Data = Convert.ToBase64String(v.Bytes ?? []) } : new TargetState { Exists = false };
    }

    private static void Write(VisualEffectSetting setting, bool on, MutationContext ctx)
    {
        if (setting.Spi is { } kind)
            ctx.SystemParameters.Set(kind, on);
        else
            ctx.RegistryWriter.SetValue("HKCU", View, PersonalizeKey, TransparencyValue, RegDword, BitConverter.GetBytes(on ? 1u : 0u));
    }

    private static TargetState StateOf(VisualEffectSetting setting, bool on) => setting.Spi is not null
        ? new TargetState { Exists = true, Kind = SpiKind, Data = on ? "1" : "0" }
        : new TargetState { Exists = true, Kind = RegDword, Data = Convert.ToBase64String(BitConverter.GetBytes(on ? 1u : 0u)) };

    /// <summary>켬 여부. 값이 없으면(투명 효과) 기본값인 켬으로 본다.</summary>
    private static bool IsOn(TargetState state) =>
        state.Exists != true || (state.Kind == SpiKind ? state.Data == "1" : state.Data != Convert.ToBase64String(BitConverter.GetBytes(0u)));

    private static ApplyOutcome Failed(string code) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code));

    private static RollbackOutcome RollbackFailed(string code) => new(RollbackStatus.Failed, null, new ErrorInfo(code));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
