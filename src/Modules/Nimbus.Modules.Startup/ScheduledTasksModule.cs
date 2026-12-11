// 설계 근거: docs/design/modules.md F-07. 사용자 로그온 때 시작되는 예약 작업의 사용/사용 안 함을 바꾼다.
// 작업 정의(XML)는 건드리지 않고 Enabled 플래그만 바꾼다. Microsoft 폴더의 시스템 작업과 제품 자신의 작업은 목록에서 뺀다.
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Nimbus.Core.History;
using L1Rules = Nimbus.Core.Policy.L1Rules;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Startup;

[Module("F-07", "startup.tasks", ModuleCategory.Startup, ElevationRequirement.Partial, RiskLevel.Low, RollbackKind.Full, 310,
    LockedOnManagedPc = true)]
public sealed class ScheduledTasksModule : IOptimizationModule
{
    public const string DisableOperation = "DisableScheduledTask";
    public const string DetailCommand = "command";
    public const string DetailPath = "taskPath";

    public ModuleDescriptor Descriptor { get; } = new(
        "F-07", "startup.tasks", ModuleCategory.Startup, ScopeSupport.Both, ElevationRequirement.Partial,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, true,
        ModuleDescriptor.DefaultScanTimeout, 310);

    // ---- Scan ----

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        IReadOnlyList<TaskInfo> tasks = [];
        try
        {
            tasks = ctx.Tasks.Enumerate(false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or COMException)
        {
            issues.Add(new ScanIssue("E_ACCESS_DENIED", new ResourceKey("startup.issue.accessDenied"), null));
        }
        catch (NotSupportedException)
        {
            issues.Add(new ScanIssue("E_UNSUPPORTED", new ResourceKey("startup.issue.unsupported"), null));
        }

        foreach (var task in tasks.OrderBy(t => t.TaskPath, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            if (task.Hidden || !IsUserVisible(task.TaskPath))
                continue;

            string? xml;
            try
            {
                xml = ctx.Tasks.GetXml(task.TaskPath);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or COMException)
            {
                issues.Add(new ScanIssue("E_ACCESS_DENIED", new ResourceKey("startup.issue.accessDenied"), task.TaskPath));
                continue;
            }

            var info = xml is null ? null : TaskXmlInfo.Parse(xml);
            if (info is null || !info.HasLogonTrigger)
                continue;

            var scope = info.IsUserTask(ctx.Environment.UserSid, System.Environment.UserName) ? ChangeScope.User : ChangeScope.Machine;
            var details = new Dictionary<string, string> { [DetailPath] = task.TaskPath };
            if (info.Command is not null) details[DetailCommand] = info.Command;
            if (info.Author is not null) details["author"] = info.Author;

            items.Add(new ScanItem(
                TargetId: task.TaskPath,
                Target: TargetFor(task.TaskPath),
                DisplayNameKey: new ResourceKey("startup.task"),
                DisplayNameLiteral: NameOf(task.TaskPath),
                DescriptionId: null,
                Scope: scope,
                Risk: RiskLevel.Low,
                Rollback: RollbackKind.Full,
                DefaultSelected: false,
                Current: new TargetState { Exists = true, Enabled = task.Enabled, TaskXmlSha256 = Hash(xml!) },
                Proposed: task.Enabled ? new TargetState { Exists = true, Enabled = false } : null,
                EstimatedBytes: null,
                ItemCount: 1,
                Badges: task.Enabled ? [] : ["disabled"],
                Fingerprint: Hash($"{task.TaskPath}|{task.Enabled}|{Hash(xml!)}"),
                Details: details));
        }

        return Task.FromResult(new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, issues.Count == 0 ? ScanStatus.Completed : ScanStatus.Partial, items,
            new ScanCoverage(0, ctx.Host == HostKind.Elevated, null), issues));
    }

    /// <summary>목록에 올릴 작업 경로: \Microsoft\ 아래 시스템 작업과 제품 자신의 폴더(Nimbus) 작업은 제외한다.</summary>
    internal static bool IsUserVisible(string taskPath) => !L1Rules.IsDeniedScheduledTask(taskPath);

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (item.Proposed is null)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "F07.AlreadyDisabled"));
                continue;
            }

            if (!IsOurTarget(item.Target))
            {
                excluded.Add(new ExcludedItem(item.TargetId, "L1.MicrosoftTask"));
                continue;
            }

            if (ctx.Policy.ManagedPc.IsManaged)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "C8.ManagedPc"));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, DisableOperation, item.Target, item.Current, item.Proposed,
                item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            changes.Any(c => c.Scope == ChangeScope.Machine), RestorePointRequirement.Attempt, 0, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(IsOurTarget(target) ? ReadState(ctx, target.TaskPath!) : (TargetState?)null);

    // ---- Capture / Apply / Verify / Rollback ----

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!IsOurTarget(change.Target) || !HostAllows(change.Scope, ctx))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadState(ctx, change.Target.TaskPath!);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!IsOurTarget(change.Target) || !HostAllows(change.Scope, ctx))
            return Task.FromResult(Failed(new ErrorInfo(ErrorCodes.NotPermittedInHost)));

        var path = change.Target.TaskPath!;
        var current = ReadState(ctx, path);
        if (current.Exists != true)
            return Task.FromResult(Failed(new ErrorInfo(ErrorCodes.TargetGone)));
        if (current.Enabled == false)
            return Task.FromResult(new ApplyOutcome(true, current, null, 0, 1, 0, false, null)); // M-3: 멱등
        if (change.ExpectedBefore?.TaskXmlSha256 is { } expected && current.TaskXmlSha256 != expected)
            return Task.FromResult(Failed(new ErrorInfo(ErrorCodes.TargetChanged)));

        try
        {
            ctx.TaskWriter.SetEnabled(path, false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or COMException)
        {
            return Task.FromResult(Failed(new ErrorInfo(ErrorCodes.AccessDenied)));
        }

        return Task.FromResult(new ApplyOutcome(true, ReadState(ctx, path), null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!IsOurTarget(change.Target))
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadState(ctx, change.Target.TaskPath!);
        return Task.FromResult(new VerifyOutcome(now.Exists == true && now.Enabled == false ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null || !IsOurTarget(target) || !HostAllows(token.Scope, ctx)
            || token.BeforeSha256 != BackupHash.Compute(request.Before.State))
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.TokenMismatch)));

        var path = target.TaskPath!;
        var current = ReadState(ctx, path);
        if (current.Exists != true)
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.TargetGone)));
        if (current.Enabled == request.Before.State.Enabled)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));
        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current.Enabled != request.ExpectedAfter.Enabled)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        try
        {
            ctx.TaskWriter.SetEnabled(path, request.Before.State.Enabled ?? true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or COMException)
        {
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.AccessDenied)));
        }

        var after = ReadState(ctx, path);
        return Task.FromResult(after.Enabled == request.Before.State.Enabled
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    // ---- 도우미 ----

    private static TargetRef TargetFor(string taskPath) => new() { Type = TargetType.ScheduledTask, TaskPath = taskPath };

    private static bool IsOurTarget(TargetRef target) =>
        target.Type == TargetType.ScheduledTask && !string.IsNullOrEmpty(target.TaskPath) && IsUserVisible(target.TaskPath);

    private static bool HostAllows(ChangeScope scope, MutationContext ctx) =>
        ctx.Scope == scope && (scope != ChangeScope.Machine || ctx.Host == HostKind.Elevated);

    private static TargetState ReadState(ScanContext ctx, string taskPath)
    {
        var task = ctx.Tasks.Enumerate(true).FirstOrDefault(t => string.Equals(t.TaskPath, taskPath, StringComparison.OrdinalIgnoreCase));
        if (task is null)
            return new TargetState { Exists = false };

        var xml = ctx.Tasks.GetXml(task.TaskPath);
        return new TargetState { Exists = true, Enabled = task.Enabled, TaskXmlSha256 = xml is null ? null : Hash(xml) };
    }

    private static string NameOf(string taskPath) => taskPath[(taskPath.LastIndexOf('\\') + 1)..];

    private static ApplyOutcome Failed(ErrorInfo error) => new(false, null, null, 0, 0, 0, false, error);

    private static RollbackOutcome RollbackFailed(ErrorInfo error) => new(RollbackStatus.Failed, null, error);

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    /// <summary>작업 정의 XML에서 목록에 필요한 값만 읽는다. 형식이 깨졌으면 null.</summary>
    private sealed record TaskXmlInfo(bool HasLogonTrigger, string? UserId, string? Command, string? Author)
    {
        public static TaskXmlInfo? Parse(string xml)
        {
            try
            {
                var doc = XDocument.Parse(xml);
                string? First(string name) => doc.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim();

                // 꺼진 트리거(Enabled=false)는 로그온 때 시작하지 않으므로 세지 않는다.
                var logon = doc.Descendants().Any(e => e.Name.LocalName == "LogonTrigger"
                    && !string.Equals(e.Elements().FirstOrDefault(c => c.Name.LocalName == "Enabled")?.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase));
                return new TaskXmlInfo(logon, First("UserId"), First("Command"), First("Author"));
            }
            catch (System.Xml.XmlException)
            {
                return null;
            }
        }

        public bool IsUserTask(string userSid, string userName) =>
            !string.IsNullOrEmpty(UserId)
            && (string.Equals(UserId, userSid, StringComparison.OrdinalIgnoreCase)
                || string.Equals(UserId[(UserId.LastIndexOf('\\') + 1)..], userName, StringComparison.OrdinalIgnoreCase));
    }
}
