// 설계 근거: docs/design/modules.md 3.1절(F-02·F-04·F-05). 공통 스캔·적용 순서(3.1.3, 3.1.4)를 구현한다.
// 모든 항목은 되돌릴 수 없다(RollbackKind.None). 대신 적용 직전 재확인으로 위험을 줄인다:
// 대상 재구성(허용 루트·규칙·프로필), 실행 중 앱 확인, 경과일·재분석 지점·하드 링크 필터 재적용.
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Cleanup;

public abstract class FileCleanupModuleBase : IOptimizationModule
{
    public const string DeleteOperation = "DeleteFiles";
    public const string AppRunningBadge = "AppRunning";
    public const string IrreversibleBadge = "Irreversible";
    public const string SkippedAppRunning = "Skipped.AppRunning";
    /// <summary><see cref="ScanItem.Details"/> 키. 값이 "true"인 항목만 예약 정리기가 실행한다(F-19).</summary>
    public const string SchedulableDetail = "schedulable";
    public const string MinAgeParameter = RecycleBinTargets.MinAgeParameter;

    public abstract ModuleDescriptor Descriptor { get; }

    internal abstract Task<IReadOnlyList<CleanupTarget>> BuildTargetsAsync(ScanContext ctx, RootListings listings, CancellationToken ct);

    /// <summary>PlannedChange.Parameters에 넣을 모듈별 값(적용 때 후보를 다시 고를 때 쓴다).</summary>
    internal virtual IReadOnlyDictionary<string, string> PlanParameters(PreviewContext ctx) => new Dictionary<string, string>();

    // ---- Scan ----

    public async Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var listings = new RootListings(ctx.Files);
        var targets = await BuildTargetsAsync(ctx, listings, ct);
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        var skippedPaths = 0;
        foreach (var target in targets)
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<FileEntry> entries;
            try
            {
                entries = await listings.GetAsync(target.Root, ct);
            }
            catch (Exception ex) when (target.Scope == ChangeScope.Machine && ctx.Host != HostKind.Elevated
                && ex is UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
            {
                // UI는 시스템 폴더를 못 읽을 수 있다. 크기를 모르는 항목으로 두고 상승 작업자가 적용 때 다시 센다.
                issues.Add(new ScanIssue(ErrorCodes.AccessDenied, new ResourceKey("cleanup.issue.elevatedOnly"), target.TargetId));
                items.Add(new ScanItem(
                    target.TargetId, target.Ref, target.NameKey, target.NameLiteral, target.DescriptionId, target.Scope, target.Risk,
                    RollbackKind.None, target.DefaultSelected, null, null, null, null, [IrreversibleBadge], Hash($"{target.TargetId}|unknown"),
                    RootDetails(target)));
                continue;
            }

            var selection = target.Select(entries, ctx.Clock.UtcNow, new Dictionary<string, string>());
            skippedPaths += selection.SkippedReparsePoints;
            var bytes = selection.Candidates.Sum(c => c.Entry.Size);
            var running = IsRunning(target, ctx, entries);
            items.Add(new ScanItem(
                target.TargetId, target.Ref, target.NameKey, target.NameLiteral, target.DescriptionId, target.Scope, target.Risk,
                RollbackKind.None, target.DefaultSelected && !running,
                Counts(selection.Candidates.Count, bytes), Counts(0, 0), bytes, selection.Candidates.Count,
                running ? [IrreversibleBadge, AppRunningBadge] : [IrreversibleBadge],
                Hash($"{target.TargetId}|{selection.Candidates.Count}|{bytes}"), RootDetails(target)));
        }

        return new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, issues.Count == 0 ? ScanStatus.Completed : ScanStatus.Partial, items,
            new ScanCoverage(skippedPaths, ctx.Host == HostKind.Elevated, null), issues);
    }

    /// <summary>S-07 경로 미리보기용. 허용 루트 이름만 담고 실제 경로·파일 목록은 담지 않는다. 예약 실행 가능 여부도 함께 싣는다.</summary>
    private static IReadOnlyDictionary<string, string> RootDetails(CleanupTarget target) =>
        new Dictionary<string, string>
        {
            ["root"] = target.Root.ToString(),
            [SchedulableDetail] = target.Schedulable ? "true" : "false",
        };

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        var parameters = PlanParameters(ctx);
        long estimated = 0;
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (item.Badges.Contains(AppRunningBadge))
            {
                excluded.Add(new ExcludedItem(item.TargetId, SkippedAppRunning));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            estimated += item.EstimatedBytes ?? 0;
            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, DeleteOperation, item.Target, item.Current, item.Proposed,
                item.Scope, item.Risk, RollbackKind.None, verdict.Decision, item.Fingerprint, parameters));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            false, RestorePointRequirement.None, estimated, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 ----

    public async Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct)
    {
        var listings = new RootListings(ctx.Files);
        var resolved = await ResolveAsync(target, ctx, listings, ct);
        if (resolved is null)
        {
            return null;
        }

        var selection = resolved.Select(await listings.GetAsync(resolved.Root, ct), ctx.Clock.UtcNow, new Dictionary<string, string>());
        return Counts(selection.Candidates.Count, selection.Candidates.Sum(c => c.Entry.Size));
    }

    // ---- Capture / Apply / Verify / Rollback ----

    public async Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        var listings = new RootListings(ctx.Files);
        var resolved = await ResolveForApplyAsync(change, ctx, listings, ct)
            ?? throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);
        var selection = resolved.Select(await listings.GetAsync(resolved.Root, ct), ctx.Clock.UtcNow, change.Parameters);
        var state = Counts(selection.Candidates.Count, selection.Candidates.Sum(c => c.Entry.Size));
        return new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state));
    }

    public async Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        var listings = new RootListings(ctx.Files);
        var target = await ResolveForApplyAsync(change, ctx, listings, ct);
        if (target is null)
        {
            return Failed(ErrorCodes.NotPermittedInHost);
        }

        // 스캔 이후에 열린 앱을 다시 확인한다. 실행 중이면 지우지 않고 건너뛴다.
        var entries = await listings.GetAsync(target.Root, ct);
        var selection = target.Select(entries, ctx.Clock.UtcNow, change.Parameters);
        if (IsRunning(target, ctx, entries))
        {
            ctx.Log.Write(LogLevel.Information, "cleanup.skipped.appRunning", target.TargetId);
            return new ApplyOutcome(false, Counts(selection.Candidates.Count, selection.Candidates.Sum(c => c.Entry.Size)), 0, 0,
                selection.Candidates.Count, selection.Candidates.Sum(c => c.Entry.Size), false, new ErrorInfo(ErrorCodes.Precondition, DetailCode: AppRunningBadge));
        }

        return DeleteCandidates(target, selection, ctx, ct);
    }

    public async Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        var listings = new RootListings(ctx.Files);
        var target = await ResolveForApplyAsync(change, ctx, listings, ct);
        if (target is null)
        {
            return new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost);
        }

        var selection = target.Select(await listings.GetAsync(target.Root, ct), ctx.Clock.UtcNow, change.Parameters);
        var observed = Counts(selection.Candidates.Count, selection.Candidates.Sum(c => c.Entry.Size));
        var matched = selection.Candidates.Count == 0 || selection.Candidates.Count < (before.State.FileCount ?? long.MaxValue);
        return new VerifyOutcome(matched ? VerifyStatus.Matched : VerifyStatus.Mismatch, observed, null);
    }

    /// <summary>삭제형은 되돌릴 수 없다. 상태를 읽지도 않는다.</summary>
    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
        Task.FromResult(new RollbackOutcome(RollbackStatus.NotRollbackable, null, null));

    // ---- 도우미 ----

    internal static ApplyOutcome DeleteCandidates(CleanupTarget target, CleanupSelection selection, MutationContext ctx, CancellationToken ct)
    {
        long freed = 0, skippedBytes = 0;
        int processed = 0, skipped = 0, locked = 0, denied = 0;
        var root = target.Root.ToString();

        // 쌍(휴지통 $R + $I)은 표식($I)을 마지막에 지우고, 앞선 삭제가 하나라도 건너뛰어졌으면 표식은 남긴다.
        var groups = selection.Candidates.GroupBy(c => c.PairId ?? Guid.NewGuid().ToString("N"));
        foreach (var group in groups)
        {
            var groupIntact = true;
            foreach (var candidate in group.OrderBy(c => c.IsMarker))
            {
                ct.ThrowIfCancellationRequested();
                var entry = candidate.Entry;
                if (candidate.IsMarker && !groupIntact)
                {
                    skipped++;
                    skippedBytes += entry.Size;
                    continue;
                }

                switch (ctx.FileWriter.DeleteUnderRoot(root, entry, entry.LastWriteUtc))
                {
                    case DeleteResult.Deleted:
                        processed++;
                        freed += entry.Size;
                        break;
                    case DeleteResult.Gone:
                        break;
                    case DeleteResult.Locked:
                        locked++;
                        goto default;
                    case DeleteResult.AccessDenied:
                        denied++;
                        goto default;
                    default:
                        groupIntact = false;
                        skipped++;
                        skippedBytes += entry.Size;
                        break;
                }
            }
        }

        if (locked > 0)
        {
            ctx.Log.Write(LogLevel.Information, "cleanup.locked", $"{target.TargetId}:{locked}");
        }

        var remaining = Counts(selection.Candidates.Count - processed, selection.Candidates.Sum(c => c.Entry.Size) - freed);
        // 하나도 못 지우고 건너뛰기만 했으면 실패, 일부라도 지웠으면 성공(건너뜀은 개수·크기로 집계).
        var error = processed == 0 && skipped > 0
            ? new ErrorInfo(locked >= denied ? ErrorCodes.Locked : ErrorCodes.AccessDenied)
            : null;
        return new ApplyOutcome(error is null, remaining, freed, processed, skipped, skippedBytes, false, error);
    }

    private static bool IsRunning(CleanupTarget target, ScanContext ctx, IReadOnlyList<FileEntry> entries)
    {
        // IProcessInspector는 이미지 경로로 묻는다. 규칙은 실행 파일 이름만 알므로 이름을 넘기고, 어댑터가 파일 이름으로 맞춘다.
        if (target.ProcessNames.Any(ctx.Processes.IsRunning))
        {
            return true;
        }

        return target.LockFiles.Any(lockFile =>
        {
            var segments = RuleTargets.Split(lockFile);
            return entries.Any(e => RuleTargets.Split(e.RelativePath) is var s && s.Length == segments.Length && RuleTargets.StartsWith(s, segments));
        });
    }

    private async Task<CleanupTarget?> ResolveAsync(TargetRef target, ScanContext ctx, RootListings listings, CancellationToken ct)
    {
        if (target.Type != TargetType.FileSet)
        {
            return null;
        }

        var key = TargetKeys.Of(target);
        return (await BuildTargetsAsync(ctx, listings, ct)).FirstOrDefault(t => TargetKeys.Of(t.Ref) == key);
    }

    /// <summary>변경 단계용: 범위와 호스트가 맞고 지금 다시 만든 대상 목록에 있는 참조만 허용한다.</summary>
    private async Task<CleanupTarget?> ResolveForApplyAsync(PlannedChange change, MutationContext ctx, RootListings listings, CancellationToken ct)
    {
        // 시스템 범위는 상승 작업자에서만, 사용자 범위는 상승 작업자 밖에서만 지운다. UI 프로세스가 시스템 폴더를 직접 지우는 길은 없다.
        if (change.ModuleId != Descriptor.Id || change.Scope != ctx.Scope || !Descriptor.IsAllowedOn(ctx.Host)
            || (change.Scope == ChangeScope.Machine) != (ctx.Host == HostKind.Elevated))
        {
            return null;
        }

        var target = await ResolveAsync(change.Target, ctx, listings, ct);
        return target?.Scope == change.Scope ? target : null;
    }

    private static TargetState Counts(long count, long bytes) => new() { FileCount = count, TotalBytes = bytes };

    private static ApplyOutcome Failed(string code) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
