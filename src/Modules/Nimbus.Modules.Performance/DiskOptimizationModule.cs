// 설계 근거: docs/design/modules.md 3.8절(F-23). 스캔은 일반 권한(볼륨·TRIM·예약 작업 읽기), 적용은 상승 작업자에서만 한다.
// 적용 작업은 둘뿐이다: defrag.exe <볼륨> /O /U 고정(DefragCommand), \Microsoft\Windows\Defrag\ScheduledDefrag 켜기(끄기는 L1 거부).
// 최적화 실행은 롤백이 없고, 예약 작업 켜기는 원래 Enabled 값으로 되돌린다.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using L1Rules = Nimbus.Core.Policy.L1Rules;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Performance;

[Module("F-23", "performance.diskOptimization", ModuleCategory.Performance, ElevationRequirement.Required, RiskLevel.Low, RollbackKind.Partial, 830,
    Scopes = ScopeSupport.Machine, AllowedHosts = HostKind.Ui | HostKind.Elevated)]
public sealed class DiskOptimizationModule : IOptimizationModule
{
    public const string OptimizeOperation = "RunDefragOptimize";
    public const string EnableScheduleOperation = "SetScheduledDefragEnabled";
    public const string ScheduleId = "defrag.schedule";
    public const string VolumePrefix = "volume:";

    public const string NotApplicableBadge = "NotApplicable";
    public const string OnBatteryBadge = "OnBattery";
    public const string NotFoundBadge = "NotFound";
    public const string NotApplicableReason = "F23.NotApplicable";
    public const string AlreadyEnabledReason = "F23.AlreadyEnabled";
    public const string StillRunningDetail = "StillRunningInBackground";

    public const string DetailMedia = "media";
    public const string DetailFileSystem = "fileSystem";
    public const string DetailTrimSupported = "trimSupported";
    public const string DetailTrimEnabled = "trimEnabled";
    public const string DetailLastOptimized = "lastOptimized";

    private const string TargetKey = "DiskOptimize";

    private readonly TimeSpan _defragTimeout;

    public DiskOptimizationModule() : this(TimeSpan.FromHours(2))
    {
    }

    internal DiskOptimizationModule(TimeSpan defragTimeout) => _defragTimeout = defragTimeout;

    public ModuleDescriptor Descriptor { get; } = new(
        "F-23", "performance.diskOptimization", ModuleCategory.Performance, ScopeSupport.Machine, ElevationRequirement.Required,
        RiskLevel.Low, RollbackKind.Partial, HostKind.Ui | HostKind.Elevated, false, false,
        ModuleDescriptor.DefaultScanTimeout, 830);

    private static TargetRef VolumeRef(string volume) => new() { Type = TargetType.SystemParameter, Key = TargetKey, ValueName = volume };

    private static TargetRef ScheduleRef { get; } = new() { Type = TargetType.ScheduledTask, TaskPath = L1Rules.ScheduledDefragTaskPath };

    // ---- Scan ----

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        DiskOptimizationSnapshot? snapshot = null;
        try
        {
            snapshot = DiskOptimizationCollector.Collect(ctx);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException or COMException)
        {
            issues.Add(new ScanIssue(ex is NotSupportedException ? "E_UNSUPPORTED" : ErrorCodes.AccessDenied,
                new ResourceKey("performance.diskOptimization.issue.unavailable"), null));
        }

        if (snapshot is not null)
        {
            foreach (var volume in snapshot.Volumes)
            {
                ct.ThrowIfCancellationRequested();
                items.Add(VolumeItem(volume, snapshot));
            }

            items.Add(ScheduleItem(snapshot.ScheduledDefrag));
        }

        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, issues.Count == 0 ? ScanStatus.Completed : ScanStatus.Partial, items,
            new ScanCoverage(0, ctx.Host == HostKind.Elevated, null), issues));
    }

    private static ScanItem VolumeItem(DiskVolumeStatus v, DiskOptimizationSnapshot snapshot)
    {
        var badges = new List<string>();
        if (!v.Applicable)
        {
            badges.Add(NotApplicableBadge);
        }
        else if (snapshot.OnBattery == true)
        {
            badges.Add(OnBatteryBadge);
        }

        var details = new Dictionary<string, string>
        {
            [DetailMedia] = v.Media.ToString(),
            [DetailFileSystem] = v.FileSystem,
            [DetailLastOptimized] = v.LastOptimizedUtc?.ToString("O") ?? "unknown",
        };
        if (v.TrimSupported is { } trim) details[DetailTrimSupported] = trim ? "1" : "0";
        if (snapshot.TrimEnabled is { } trimEnabled) details[DetailTrimEnabled] = trimEnabled ? "1" : "0";

        return new ScanItem(
            TargetId: VolumePrefix + v.Volume,
            Target: VolumeRef(v.Volume),
            DisplayNameKey: new ResourceKey("performance.diskOptimization.volume"),
            DisplayNameLiteral: v.Volume,
            DescriptionId: null,
            Scope: ChangeScope.Machine,
            Risk: RiskLevel.Low,
            Rollback: RollbackKind.None,
            DefaultSelected: false,
            Current: new TargetState { Exists = true },
            Proposed: null,
            EstimatedBytes: null,
            ItemCount: 1,
            Badges: badges,
            Fingerprint: Hash($"{v.Volume}|{v.FileSystem}|{v.Media}|{v.LastOptimizedUtc:O}"),
            Details: details);
    }

    private static ScanItem ScheduleItem(ScheduledDefragStatus status) => new(
        TargetId: ScheduleId,
        Target: ScheduleRef,
        DisplayNameKey: new ResourceKey("performance.diskOptimization.schedule"),
        DisplayNameLiteral: "Scheduled optimization",
        DescriptionId: null,
        Scope: ChangeScope.Machine,
        Risk: RiskLevel.Low,
        Rollback: RollbackKind.Full,
        DefaultSelected: status.Exists && !status.Enabled,
        Current: new TargetState { Exists = status.Exists, Enabled = status.Exists ? status.Enabled : null },
        Proposed: status.Exists && !status.Enabled ? new TargetState { Exists = true, Enabled = true } : null,
        EstimatedBytes: null,
        ItemCount: 1,
        Badges: status.Exists ? [] : [NotFoundBadge],
        Fingerprint: Hash($"{ScheduleId}|{status.Exists}|{status.Enabled}"),
        Details: null);

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            var operation = OperationOf(item.TargetId);
            if (operation is null)
            {
                continue;
            }

            if (item.Badges.Contains(NotApplicableBadge))
            {
                excluded.Add(new ExcludedItem(item.TargetId, NotApplicableReason));
                continue;
            }

            if (operation == EnableScheduleOperation && item.Proposed is null)
            {
                excluded.Add(new ExcludedItem(item.TargetId, AlreadyEnabledReason));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, ChangeScope.Machine, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, operation, item.Target, item.Current, item.Proposed,
                ChangeScope.Machine, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            changes.Count > 0, RestorePointRequirement.None, 0, scan.DefinitionsVersion));
    }

    private static string? OperationOf(string targetId) =>
        targetId == ScheduleId ? EnableScheduleOperation
        : targetId.StartsWith(VolumePrefix, StringComparison.Ordinal) && DefragCommand.IsValidVolume(targetId[VolumePrefix.Length..]) ? OptimizeOperation
        : null;

    // ---- 상태 읽기 ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(target == ScheduleRef ? ReadSchedule(ctx) : IsVolumeTarget(target) ? new TargetState { Exists = true } : (TargetState?)null);

    private static TargetState ReadSchedule(ScanContext ctx)
    {
        var task = ctx.Tasks.Enumerate(true).FirstOrDefault(t => L1Rules.IsScheduledDefragTask(t.TaskPath));
        return task is null ? new TargetState { Exists = false } : new TargetState { Exists = true, Enabled = task.Enabled };
    }

    private static bool IsVolumeTarget(TargetRef t) =>
        t.Type == TargetType.SystemParameter && t.Key == TargetKey && DefragCommand.IsValidVolume(t.ValueName);

    // ---- Capture / Apply / Verify / Rollback ----

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!IsPermitted(change, ctx))
        {
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);
        }

        var state = change.Target == ScheduleRef ? ReadSchedule(ctx) : new TargetState { Exists = true };
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public async Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!IsPermitted(change, ctx))
        {
            return Failed(ErrorCodes.NotPermittedInHost);
        }

        return change.Operation == OptimizeOperation
            ? await OptimizeAsync(change, ctx, ct)
            : EnableSchedule(change, ctx);
    }

    /// <summary>호스트·범위·모듈·작업·대상 참조가 이 모듈이 만든 고정 대상과 일치할 때만 허용한다.</summary>
    private bool IsPermitted(PlannedChange change, MutationContext ctx)
    {
        if (change.ModuleId != Descriptor.Id || change.Scope != ChangeScope.Machine || ctx.Scope != ChangeScope.Machine || ctx.Host != HostKind.Elevated)
        {
            return false;
        }

        return change.Operation == OptimizeOperation
            ? IsVolumeTarget(change.Target)
            : change.Operation == EnableScheduleOperation && change.Target == ScheduleRef;
    }

    private async Task<ApplyOutcome> OptimizeAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        // 스캔 뒤 볼륨이 바뀌었을 수 있으므로 적용 직전에 NTFS 고정 볼륨인지 다시 확인한다.
        var command = DefragCommand.Create(change.Target.ValueName);
        VolumeInfo? volume;
        try
        {
            volume = ctx.Volumes.Enumerate().FirstOrDefault(v => string.Equals(v.Volume, command?.Volume, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log.Write(LogLevel.Error, "performance.disk.enumerateFailed", ex.GetType().Name);
            return Failed(ErrorCodes.Precondition);
        }

        if (command is null || volume is null)
        {
            return Failed(ErrorCodes.TargetGone);
        }

        if (!DiskOptimizationCollector.IsApplicable(volume.FileSystem))
        {
            return Failed(ErrorCodes.Precondition, NotApplicableBadge);
        }

        ToolRunResult result;
        try
        {
            result = await ctx.DefragRunner.RunAsync(command, _defragTimeout, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log.Write(LogLevel.Error, "performance.disk.defragStartFailed", ex.GetType().Name);
            return Failed(ErrorCodes.ExternalTool, "StartFailed");
        }

        // 시간 초과면 기다리기만 멈춘 것이며 defrag는 OS에서 계속 돈다(앱이 닫혀도 마찬가지).
        if (result.TimedOut)
        {
            return Failed(ErrorCodes.Timeout, StillRunningDetail);
        }

        return result.ExitCode == 0
            ? new ApplyOutcome(true, new TargetState { Exists = true }, null, 1, 0, 0, false, null)
            : Failed(ErrorCodes.ExternalTool, $"ExitCode.{result.ExitCode}");
    }

    private static ApplyOutcome EnableSchedule(PlannedChange change, MutationContext ctx)
    {
        // 끄기 요청은 만들 수 없다: 원하는 상태가 '켜짐'이 아니면 L1 거부.
        if (change.Desired?.Enabled != true)
        {
            return Failed(ErrorCodes.PolicyLocked);
        }

        var current = ReadSchedule(ctx);
        if (current.Exists != true)
        {
            return Failed(ErrorCodes.TargetGone);
        }

        if (current.Enabled == true)
        {
            return new ApplyOutcome(true, current, null, 0, 1, 0, false, null); // M-3: 멱등
        }

        try
        {
            ctx.TaskWriter.SetEnabled(L1Rules.ScheduledDefragTaskPath, true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or COMException)
        {
            return Failed(ErrorCodes.AccessDenied);
        }

        return new ApplyOutcome(true, ReadSchedule(ctx), null, 1, 0, 0, false, null);
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!IsPermitted(change, ctx))
        {
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));
        }

        if (change.Operation == OptimizeOperation)
        {
            return Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, null, null)); // 종료 코드로 이미 확인했다.
        }

        var now = ReadSchedule(ctx);
        return Task.FromResult(new VerifyOutcome(now.Exists == true && now.Enabled == true ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);

        // 최적화 실행(볼륨 대상)은 되돌릴 수 없다.
        if (token.ModuleId == Descriptor.Id && target is not null && IsVolumeTarget(target))
        {
            return Task.FromResult(new RollbackOutcome(RollbackStatus.NotRollbackable, null, null));
        }

        if (token.ModuleId != Descriptor.Id || target is null || target != ScheduleRef || token.Scope != ChangeScope.Machine
            || ctx.Scope != ChangeScope.Machine || ctx.Host != HostKind.Elevated || token.BeforeSha256 != BackupHash.Compute(request.Before.State))
        {
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.TokenMismatch)));
        }

        var current = ReadSchedule(ctx);
        if (current.Exists != true)
        {
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.TargetGone)));
        }

        if (current.Enabled == request.Before.State.Enabled)
        {
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));
        }

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current.Enabled != request.ExpectedAfter.Enabled)
        {
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));
        }

        try
        {
            ctx.TaskWriter.SetEnabled(L1Rules.ScheduledDefragTaskPath, request.Before.State.Enabled ?? false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or COMException)
        {
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.AccessDenied)));
        }

        var after = ReadSchedule(ctx);
        return Task.FromResult(after.Enabled == request.Before.State.Enabled
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static ApplyOutcome Failed(string code, string? detail = null) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code, DetailCode: detail));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
