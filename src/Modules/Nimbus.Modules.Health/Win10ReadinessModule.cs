// 설계 근거: docs/design/modules.md 3.7절(F-17). Windows 10(빌드 22000 미만)에서만 활성이다.
// ① 요건 점검(CheckRequirements): TPM 2.0·보안 부팅·UEFI·CPU·RAM·저장소를 항목별 충족/미충족/확인 불가로 낸다(읽기 전용, 일반 권한).
// ② 위험 설정 점검(Scan): wuauserv 사용 안 함, Defender 정책(DisableAntiSpyware·DisableRealtimeMonitoring = 1)이면서 다른 백신이 없는 경우를
//    ScanItem(Machine, Low, Full, DefaultSelected=false)으로 만든다. 관리되는 PC는 점검하지 않는다(C8).
// ③ 적용(RestoreRiskySetting): 켜는 방향(서비스 → 수동, 정책 값 삭제)만 허용한다. 롤백은 캡처한 시작 유형·정책 값을 되쓴다.
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Core.Policy;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Health;

public enum RequirementVerdict { Met, NotMet, Unknown }

/// <param name="Id">tpm, secureBoot, uefi, cpu, ram, storage.</param>
/// <param name="Detail">사용자 문구를 고르는 코드(예: tpm.needsElevatedCheck, cpu.listUpdateNeeded). 없으면 null.</param>
public sealed record RequirementResult(string Id, RequirementVerdict Verdict, string? Detail = null);

public enum OsSupportState { Supported, EsuPeriod, Ended }

public sealed record ReadinessReport(IReadOnlyList<RequirementResult> Requirements, OsSupportState OsSupport, DateOnly EndOfSupport, DateOnly ConsumerEsuEnd);

[Module("F-17", "health.win10", ModuleCategory.Health, ElevationRequirement.Partial, RiskLevel.Low, RollbackKind.Full, 410,
    Scopes = ScopeSupport.Both, AllowedHosts = HostKind.Ui | HostKind.Elevated, LockedOnManagedPc = true)]
public sealed class Win10ReadinessModule : IOptimizationModule
{
    public const string RestoreOperation = "RestoreRiskySetting";
    public const string WuauservItemId = "risky.wuauserv";
    public const string AntiSpywareItemId = "risky.defender.disableAntiSpyware";
    public const string RealtimeItemId = "risky.defender.disableRealtimeMonitoring";
    public const int Windows11FirstBuild = 22000;

    public const string ManagedPcIssueCode = "C8.ManagedPc";
    public const string AntivirusUnknownIssueCode = "F17.AntivirusUnknown";

    private const string View = "64";
    private const string RegDword = "REG_DWORD";
    private const string SecureBootKey = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State";
    private const string CpuKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const long Gib = 1024L * 1024 * 1024;
    private const long Gb = 1_000_000_000L;

    private readonly CpuSupportMatcher _cpu;
    private readonly HealthThresholdsFile _thresholds;

    public Win10ReadinessModule() : this(CpuSupportLoader.BuiltinFile, HealthThresholdsLoader.BuiltinFile)
    {
    }

    internal Win10ReadinessModule(CpuSupportFile cpuSupport, HealthThresholdsFile thresholds)
    {
        _cpu = new CpuSupportMatcher(cpuSupport);
        _thresholds = thresholds;
    }

    public ModuleDescriptor Descriptor { get; } = new(
        "F-17", "health.win10", ModuleCategory.Health, ScopeSupport.Both, ElevationRequirement.Partial,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, true,
        ModuleDescriptor.DefaultScanTimeout, 410);

    // ---- 활성 조건 ----

    /// <summary>OsBuild 문자열("10.0.19045.0" 또는 "19045.0")에서 빌드 번호를 뽑는다. 읽지 못하면 0.</summary>
    internal static int ParseBuild(string osBuild)
    {
        var parts = osBuild.Split('.');
        var text = parts.Length >= 3 && parts[0] == "10" ? parts[2] : parts[0];
        return int.TryParse(text, out var build) ? build : 0;
    }

    /// <summary>Windows 10(빌드 22000 미만)에서만 참. 빌드를 읽지 못하면 비활성이다.</summary>
    public static bool IsActive(ScanContext ctx)
    {
        var build = ParseBuild(ctx.Environment.OsBuild);
        return build is > 0 and < Windows11FirstBuild;
    }

    // ---- ① 요건 점검 ----

    /// <param name="elevatedTpm">TPM 조회가 실패했을 때 사용자가 '관리자 권한으로 확인'을 눌러 얻은 결과(QueryElevatedInfo). 사용자 요청 없이는 null이다.</param>
    public ReadinessReport CheckRequirements(ScanContext ctx, TpmInfo? elevatedTpm = null)
    {
        var results = new List<RequirementResult>
        {
            CheckTpm(ctx, elevatedTpm),
            CheckSecureBoot(ctx),
            CheckUefi(ctx),
            CheckCpu(ctx),
            CheckRam(ctx),
            CheckStorage(ctx),
        };

        var w10 = _thresholds.OsSupport.Windows10;
        var end = DateOnly.Parse(w10.EndOfSupport);
        var esu = DateOnly.Parse(w10.ConsumerEsuEnd);
        var today = DateOnly.FromDateTime(ctx.Clock.UtcNow.UtcDateTime);
        var state = today <= end ? OsSupportState.Supported : today <= esu ? OsSupportState.EsuPeriod : OsSupportState.Ended;
        return new ReadinessReport(results, state, end, esu);
    }

    private static T? Safe<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception
            or System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    private static RequirementResult CheckTpm(ScanContext ctx, TpmInfo? elevatedTpm)
    {
        var tpm = Safe(ctx.Readiness.QueryTpm) ?? elevatedTpm;
        if (tpm is null)
            return new RequirementResult("tpm", RequirementVerdict.Unknown, "tpm.needsElevatedCheck");

        return tpm.IsVersion20
            ? new RequirementResult("tpm", RequirementVerdict.Met)
            : new RequirementResult("tpm", RequirementVerdict.NotMet, tpm.Present ? "tpm.version12" : "tpm.absent");
    }

    private static RequirementResult CheckSecureBoot(ScanContext ctx)
    {
        if (Safe(ctx.Readiness.GetFirmwareType) == FirmwareKind.Bios)
            return new RequirementResult("secureBoot", RequirementVerdict.NotMet, "secureBoot.legacyBios");

        var value = Safe(() => ctx.Registry.GetValue("HKLM", View, SecureBootKey, "UEFISecureBootEnabled"));
        if (value is not { Exists: true, Bytes: { Length: >= 4 } bytes })
            return new RequirementResult("secureBoot", RequirementVerdict.Unknown, "secureBoot.unreadable");

        return BitConverter.ToUInt32(bytes, 0) == 1
            ? new RequirementResult("secureBoot", RequirementVerdict.Met)
            : new RequirementResult("secureBoot", RequirementVerdict.NotMet, "secureBoot.off");
    }

    private static RequirementResult CheckUefi(ScanContext ctx) => Safe(ctx.Readiness.GetFirmwareType) switch
    {
        FirmwareKind.Uefi => new RequirementResult("uefi", RequirementVerdict.Met),
        FirmwareKind.Bios => new RequirementResult("uefi", RequirementVerdict.NotMet, "uefi.legacyBios"),
        _ => new RequirementResult("uefi", RequirementVerdict.Unknown),
    };

    private RequirementResult CheckCpu(ScanContext ctx)
    {
        var raw = Safe(() => ctx.Registry.GetValue("HKLM", View, CpuKey, "ProcessorNameString"));
        if (raw is not { Exists: true, Bytes: { Length: > 0 } bytes })
            return new RequirementResult("cpu", RequirementVerdict.Unknown, "cpu.unreadable");

        var name = Encoding.Unicode.GetString(bytes).TrimEnd('\0').Trim();
        return _cpu.Evaluate(name) switch
        {
            CpuSupportVerdict.Supported => new RequirementResult("cpu", RequirementVerdict.Met),
            CpuSupportVerdict.Unsupported => new RequirementResult("cpu", RequirementVerdict.NotMet, "cpu.unsupported"),
            _ => new RequirementResult("cpu", RequirementVerdict.Unknown, "cpu.listUpdateNeeded"), // 목록에 없으면 충족으로 단정하지 않는다.
        };
    }

    private RequirementResult CheckRam(ScanContext ctx)
    {
        var bytes = Safe(ctx.Readiness.GetInstalledMemoryBytes);
        if (bytes is null)
            return new RequirementResult("ram", RequirementVerdict.Unknown);

        return bytes >= _thresholds.Win11Requirements.MinRamGb * Gib
            ? new RequirementResult("ram", RequirementVerdict.Met)
            : new RequirementResult("ram", RequirementVerdict.NotMet, "ram.belowMinimum");
    }

    private RequirementResult CheckStorage(ScanContext ctx)
    {
        var bytes = Safe(ctx.Readiness.GetSystemVolumeBytes);
        if (bytes is null)
            return new RequirementResult("storage", RequirementVerdict.Unknown);

        return bytes >= _thresholds.Win11Requirements.MinStorageGb * Gb
            ? new RequirementResult("storage", RequirementVerdict.Met)
            : new RequirementResult("storage", RequirementVerdict.NotMet, "storage.belowMinimum");
    }

    // ---- ② 위험 설정 점검 ----

    private sealed record RiskyDefinition(string ItemId, TargetRef Target, string NameKey, string NameLiteral);

    private static readonly RiskyDefinition Wuauserv = new(WuauservItemId,
        new TargetRef { Type = TargetType.Service, ServiceName = RiskyRestoreRules.UpdateService },
        "health.win10.risky.wuauserv", "Windows Update service is disabled");

    private static readonly RiskyDefinition[] DefenderPolicies =
    [
        new(AntiSpywareItemId,
            new TargetRef { Type = TargetType.RegistryValue, Hive = "HKLM", View = View, Key = RiskyRestoreRules.DefenderPolicyKey, ValueName = RiskyRestoreRules.DisableAntiSpywareValue },
            "health.win10.risky.disableAntiSpyware", "Microsoft Defender is turned off by policy"),
        new(RealtimeItemId,
            new TargetRef { Type = TargetType.RegistryValue, Hive = "HKLM", View = View, Key = RiskyRestoreRules.RealTimeProtectionKey, ValueName = RiskyRestoreRules.DisableRealtimeMonitoringValue },
            "health.win10.risky.disableRealtimeMonitoring", "Microsoft Defender real-time protection is turned off by policy"),
    ];

    /// <summary>IPC 요청의 대상 ID(risky.*)에 해당하는 복구 대상. 알 수 없는 ID면 false.</summary>
    public static bool TryGetRestoreTarget(string targetId, out TargetRef target)
    {
        var found = targetId == WuauservItemId ? Wuauserv : DefenderPolicies.FirstOrDefault(d => d.ItemId == targetId);
        target = found?.Target!;
        return found is not null;
    }

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        var status = ScanStatus.Completed;

        if (!IsActive(ctx))
        {
            status = ScanStatus.NotApplicable;
        }
        else if (ctx.ManagedPc.IsManaged)
        {
            // C8: 관리되는 PC는 점검하지 않고 '조직에서 관리'로 표시한다.
            issues.Add(new ScanIssue(ManagedPcIssueCode, new ResourceKey("health.win10.managedByOrganization"), null));
        }
        else
        {
            var service = Safe(() => ctx.Services.QueryConfig(RiskyRestoreRules.UpdateService));
            if (service is not null && string.Equals(service.StartType, "Disabled", StringComparison.OrdinalIgnoreCase))
                items.Add(ServiceItem(service));

            CollectDefender(ctx, items, issues);
        }

        if (issues.Any(i => i.Code == AntivirusUnknownIssueCode))
            status = ScanStatus.Partial;

        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, status, items, new ScanCoverage(0, ctx.Host == HostKind.Elevated, null), issues));
    }

    private void CollectDefender(ScanContext ctx, List<ScanItem> items, List<ScanIssue> issues)
    {
        var flagged = DefenderPolicies.Where(d => IsDisabledByPolicy(ReadRegistry(ctx.Registry, d.Target))).ToList();
        if (flagged.Count == 0)
            return;

        var products = Safe(ctx.Readiness.QueryAntivirusProducts);
        if (products is null)
        {
            // WSC를 읽지 못하면 다른 백신이 있는지 알 수 없다. 안전한 쪽(항목을 만들지 않음)으로 처리한다.
            issues.Add(new ScanIssue(AntivirusUnknownIssueCode, new ResourceKey("health.win10.antivirusUnknown"), null));
            return;
        }

        if (products.Any(p => !p.IsMicrosoftDefender))
            return; // 다른 백신이 보호 중이면 Defender 정책 끄기는 위험 설정이 아니다.

        foreach (var def in flagged)
            items.Add(RegistryItem(def, ReadRegistry(ctx.Registry, def.Target)));
    }

    private static ScanItem ServiceItem(ServiceConfig service)
    {
        var current = new TargetState { Exists = true, StartType = service.StartType };
        return new ScanItem(Wuauserv.ItemId, Wuauserv.Target, new ResourceKey(Wuauserv.NameKey), Wuauserv.NameLiteral, null,
            ChangeScope.Machine, RiskLevel.Low, RollbackKind.Full, false, current,
            new TargetState { Exists = true, StartType = RiskyRestoreRules.RestoredStartType },
            null, 1, [], Hash($"{Wuauserv.ItemId}|{service.StartType}"), new Dictionary<string, string>());
    }

    private static ScanItem RegistryItem(RiskyDefinition def, TargetState current) =>
        new(def.ItemId, def.Target, new ResourceKey(def.NameKey), def.NameLiteral, null, ChangeScope.Machine, RiskLevel.Low, RollbackKind.Full,
            false, current, new TargetState { Exists = false }, null, 1, [], Hash($"{def.ItemId}|{current.Data}"), new Dictionary<string, string>());

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (ctx.Policy.ManagedPc.IsManaged)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "C8.ManagedPc"));
                continue;
            }

            // wuauserv·Defender 정책은 L1이 통째로 거부하는 대상이다. 켜는 방향만 이 규칙이 예외로 허용한다.
            var verdict = RiskyRestoreRules.Evaluate(item.Target, item.Proposed);
            if (verdict.IsDenied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? RiskyRestoreRules.ReasonRiskyDirection));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, RestoreOperation, item.Target, item.Current, item.Proposed,
                ChangeScope.Machine, item.Risk, item.Rollback, Nimbus.Engine.Model.PolicyDecision.Allowed, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            true, RestorePointRequirement.Attempt, 0, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기·Capture ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(RiskyRestoreRules.IsRestoreTarget(target) ? ReadState(target, ctx) : null);

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change.Target, change.Scope, ctx))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadState(change.Target, ctx) ?? new TargetState { Exists = false };
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    // ---- Apply ----

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change.Target, change.Scope, ctx))
            return Task.FromResult(Failed(ErrorCodes.NotPermittedInHost));

        // L1: 반대 방향(서비스 사용 안 함, 정책 값 = 1)은 어떤 경로로 와도 실행하지 않는다.
        if (RiskyRestoreRules.Evaluate(change.Target, change.Desired).IsDenied || change.Desired is null)
            return Task.FromResult(Failed(ErrorCodes.PolicyLocked));

        var current = ReadState(change.Target, ctx);
        if (current is null)
            return Task.FromResult(Failed(ErrorCodes.TargetGone));

        if (Matches(change.Target, current, change.Desired))
            return Task.FromResult(new ApplyOutcome(true, current, null, 0, 1, 0, false, null)); // M-3: 멱등

        if (change.ExpectedBefore is not null && !Matches(change.Target, current, change.ExpectedBefore))
            return Task.FromResult(Failed(ErrorCodes.TargetChanged));

        try
        {
            if (change.Target.Type == TargetType.Service)
                ctx.ServiceController.ChangeStartType(RiskyRestoreRules.UpdateService, RiskyRestoreRules.RestoredStartType);
            else
                ctx.RegistryWriter.DeleteValue(change.Target.Hive!, View, change.Target.Key!, change.Target.ValueName!);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // 레지스트리 정책 값은 Tamper Protection이 거부하면 접근 거부로 돌아온다. 사용자에게 Windows 보안 앱 안내를 보여 준다.
            return Task.FromResult(Failed(change.Target.Type == TargetType.Service ? ErrorCodes.AccessDenied : ErrorCodes.Protected));
        }

        return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!RiskyRestoreRules.IsRestoreTarget(change.Target) || change.Desired is null)
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadState(change.Target, ctx);
        return Task.FromResult(new VerifyOutcome(now is not null && Matches(change.Target, now, change.Desired) ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    // ---- Rollback ----

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null || !AllowedHere(target, token.Scope, ctx)
            || token.BeforeSha256 != BackupHash.Compute(request.Before.State)) // M-8
            return Task.FromResult(RollbackFailed(ErrorCodes.TokenMismatch));

        var before = request.Before.State;
        var current = ReadState(target, ctx);
        if (current is not null && Matches(target, current, before))
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current is not null
            && !Matches(target, current, request.ExpectedAfter))
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        try
        {
            if (target.Type == TargetType.Service)
            {
                if (string.IsNullOrEmpty(before.StartType))
                    return Task.FromResult(RollbackFailed(ErrorCodes.TokenMismatch));
                ctx.ServiceController.ChangeStartType(RiskyRestoreRules.UpdateService, before.StartType);
            }
            else if (before.Exists == true)
            {
                ctx.RegistryWriter.SetValue(target.Hive!, View, target.Key!, target.ValueName!, before.Kind ?? RegDword,
                    Convert.FromBase64String(before.Data ?? ""));
            }
            else
            {
                ctx.RegistryWriter.DeleteValue(target.Hive!, View, target.Key!, target.ValueName!);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(RollbackFailed(ErrorCodes.AccessDenied));
        }

        var after = ReadState(target, ctx);
        return Task.FromResult(after is not null && Matches(target, after, before)
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static bool AllowedHere(TargetRef target, ChangeScope scope, MutationContext ctx) =>
        RiskyRestoreRules.IsRestoreTarget(target) && scope == ChangeScope.Machine && ctx.Scope == ChangeScope.Machine && ctx.Host == HostKind.Elevated;

    private static TargetState? ReadState(TargetRef target, ScanContext ctx)
    {
        if (target.Type == TargetType.Service)
        {
            var config = Safe(() => ctx.Services.QueryConfig(RiskyRestoreRules.UpdateService));
            return config is null ? null : new TargetState { Exists = true, StartType = config.StartType };
        }

        return ReadRegistry(ctx.Registry, target);
    }

    private static TargetState ReadRegistry(IRegistryReader reg, TargetRef target)
    {
        var v = reg.GetValue(target.Hive!, target.View ?? View, target.Key!, target.ValueName!);
        return v.Exists ? new TargetState { Exists = true, Kind = v.Kind, Data = Convert.ToBase64String(v.Bytes ?? []) } : new TargetState { Exists = false };
    }

    private static bool IsDisabledByPolicy(TargetState state) =>
        state.Exists == true && state.Data is not null && Convert.FromBase64String(state.Data) is { Length: >= 4 } b && BitConverter.ToUInt32(b, 0) == 1;

    private static bool Matches(TargetRef target, TargetState a, TargetState b) => target.Type == TargetType.Service
        ? string.Equals(a.StartType, b.StartType, StringComparison.OrdinalIgnoreCase)
        : a.Exists == b.Exists && (a.Exists != true || a.Data == b.Data);

    private static ApplyOutcome Failed(string code) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code));

    private static RollbackOutcome RollbackFailed(string code) => new(RollbackStatus.Failed, null, new ErrorInfo(code));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
