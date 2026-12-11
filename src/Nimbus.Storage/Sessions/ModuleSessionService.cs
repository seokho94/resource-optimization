// 설계 근거: architecture.md 4절(트랜잭션), 5.3절(이력). 모듈 실행 결과를 세션 JSON·저널로 남기고, 저장된 세션에서 롤백한다.
// UI(사용자 범위)와 상승 작업자(시스템 범위)가 같은 코드를 쓴다. 각 호스트는 자기 범위의 HistoryStore만 넘긴다.
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Transactions;

namespace Nimbus.Storage.Sessions;

public sealed record RollbackItemResult(string ItemId, RollbackStatus Status, string? ErrorCode);

public sealed record SessionRollbackResult(string RollbackSessionId, IReadOnlyList<RollbackItemResult> Items)
{
    public bool AllRolledBack => Items.Count > 0 &&
        Items.All(i => i.Status is RollbackStatus.RolledBack or RollbackStatus.AlreadyAtBefore);
}

/// <param name="store">이 호스트 범위의 이력 저장소.</param>
/// <param name="scope">세션 범위. Machine이면 세션 ID에 "-m"을 붙인다.</param>
/// <param name="contextFactory">세션 ID로 변경 컨텍스트를 만든다(호스트·범위·레지스트리 쓰기 객체를 고정).</param>
public sealed class ModuleSessionService(
    HistoryStore store,
    SessionScope scope,
    Func<string, MutationContext> contextFactory,
    string appVersion = "0.0.0")
{
    /// <summary>
    /// 변경을 SessionRunner로 실행하고 세션 JSON을 저장한다. 저널은 <c>journal\&lt;sessionId&gt;.jsonl</c>에 남긴다
    /// (정리는 보존 정책 몫이며 여기서 지우지 않는다).
    /// </summary>
    public async Task<(SessionRecord Session, SessionRunResult Result)> ApplyAsync(
        IOptimizationModule module, IReadOnlyList<PlannedChange> changes, string? planHash, string? sessionId,
        SessionTrigger trigger, CancellationToken ct)
    {
        sessionId ??= SessionIds.New(DateTimeOffset.UtcNow, scope == SessionScope.Machine);
        MutationContext ctx = contextFactory(sessionId);
        var startedAt = ctx.Clock.UtcNow;

        var runner = new SessionRunner(module, new HistoryJournal(store, sessionId));
        SessionRunResult result = await runner.RunAsync(changes, planHash, ctx, ct).ConfigureAwait(false);

        SessionRecord session = BuildSession(sessionId, SessionKind.Apply, trigger, null, startedAt, ctx, planHash,
            result.Items.Select(ToRecord).ToArray());
        store.SaveSession(session);
        return (session, result);
    }

    /// <summary>
    /// 저장된 세션의 항목을 변경 전 값으로 되돌린다. 변경 전 값은 호스트가 자기 저장소에서 읽는다(M-8).
    /// 결과는 새 롤백 세션으로 저장하고, 되돌린 항목은 원래 세션에서도 RolledBack으로 표시한다.
    /// </summary>
    public async Task<SessionRollbackResult> RollbackAsync(
        IOptimizationModule module, string sessionId, IReadOnlyList<string>? itemIds, CancellationToken ct)
    {
        SessionRecord original = FindSession(sessionId)
            ?? throw new InvalidOperationException($"세션을 찾지 못했습니다: {sessionId}");

        string rollbackId = SessionIds.New(DateTimeOffset.UtcNow, scope == SessionScope.Machine);
        MutationContext ctx = contextFactory(sessionId);
        var startedAt = ctx.Clock.UtcNow;
        var journal = new HistoryJournal(store, rollbackId);
        long seq = 0;
        journal.Append(new JournalRecord { Seq = ++seq, Time = startedAt, Event = JournalEvent.SessionStarted });

        // 적용의 역순으로 되돌린다.
        var targets = original.Items
            .Where(i => i.ModuleId == module.Id && i.State == ItemState.Verified && (itemIds is null || itemIds.Contains(i.ItemId)))
            .Reverse()
            .ToList();

        var results = new List<RollbackItemResult>();
        var rollbackItems = new List<ItemRecord>();
        var rolledBack = new HashSet<string>();
        foreach (ItemRecord item in targets)
        {
            RollbackOutcome outcome;
            if (item.Before is null || item.RollbackKind == RollbackKind.None)
            {
                outcome = new RollbackOutcome(RollbackStatus.NotRollbackable, null, null);
            }
            else
            {
                var before = new BackupRecord(item.Before, [], item.AppliedAt ?? startedAt, BackupHash.Compute(item.Before));
                var token = new RollbackToken(sessionId, item.ItemId, item.ModuleId, scope == SessionScope.Machine ? ChangeScope.Machine : ChangeScope.User,
                    TargetKeys.Of(item.Target), before.Sha256, item.RollbackKind, ctx.Clock.UtcNow);
                var request = new RollbackRequest(token, before, item.After, ConflictResolution.StopOnConflict, rollbackId);
                try
                {
                    outcome = await module.RollbackAsync(request, ctx, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    outcome = new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.Precondition, DetailCode: ex.GetType().Name));
                }
            }

            bool ok = outcome.Status is RollbackStatus.RolledBack or RollbackStatus.AlreadyAtBefore or RollbackStatus.TargetGone;
            string? code = ok ? null : outcome.Error?.Code ?? (outcome.Status == RollbackStatus.Conflict ? ErrorCodes.TargetChanged : ErrorCodes.Precondition);
            results.Add(new RollbackItemResult(item.ItemId, outcome.Status, code));
            if (ok) rolledBack.Add(item.ItemId);

            rollbackItems.Add(item with
            {
                Before = item.After,
                After = outcome.Observed ?? item.Before,
                State = ok ? ItemState.RolledBack : ItemState.Failed,
                Error = ok ? null : new ItemError { Code = code! },
                AppliedAt = ctx.Clock.UtcNow,
            });
            journal.Append(new JournalRecord
            {
                Seq = ++seq,
                Time = ctx.Clock.UtcNow,
                Event = ok ? JournalEvent.RolledBack : JournalEvent.Failed,
                ItemId = item.ItemId,
                After = outcome.Observed,
                Error = ok ? null : new ItemError { Code = code! },
            });
        }

        journal.Append(new JournalRecord { Seq = ++seq, Time = ctx.Clock.UtcNow, Event = JournalEvent.SessionEnded });

        SessionRecord rollbackSession = BuildSession(rollbackId, SessionKind.Rollback, SessionTrigger.Rollback, sessionId, startedAt, ctx, null, rollbackItems);
        store.SaveSession(rollbackSession);

        if (rolledBack.Count > 0)
        {
            store.SaveSession(original with
            {
                Items = [.. original.Items.Select(i => rolledBack.Contains(i.ItemId) ? i with { State = ItemState.RolledBack } : i)],
            });
        }

        return new SessionRollbackResult(rollbackId, results);
    }

    public SessionRecord? FindSession(string sessionId)
    {
        string? path = store.ListSessionFiles().FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == sessionId);
        return path is null ? null : store.ReadSession(path);
    }

    private SessionRecord BuildSession(string sessionId, SessionKind kind, SessionTrigger trigger, string? rollbackOf,
        DateTimeOffset startedAt, MutationContext ctx, string? planHash, IReadOnlyList<ItemRecord> items) => new()
    {
        SchemaVersion = HistorySchema.CurrentVersion,
        SessionId = sessionId,
        Scope = scope,
        Trigger = trigger,
        Kind = kind,
        RollbackOf = rollbackOf,
        StartedAt = startedAt,
        EndedAt = ctx.Clock.UtcNow,
        AppVersion = appVersion,
        OsBuild = ctx.Environment.OsBuild,
        OsEdition = ctx.Environment.Edition.Name,
        PlanHash = planHash,
        Result = new SessionResult
        {
            Succeeded = items.Count(i => i.State == ItemState.Verified || (kind == SessionKind.Rollback && i.State == ItemState.RolledBack)),
            Skipped = items.Count(i => i.State == ItemState.Skipped),
            Failed = items.Count(i => i.State == ItemState.Failed || (kind == SessionKind.Apply && i.State == ItemState.RolledBack)),
            NeedsAttention = items.Count(i => i.State == ItemState.NeedsAttention),
        },
        Items = items,
    };

    private ItemRecord ToRecord(ItemRun run) => new()
    {
        ItemId = run.ItemId,
        ModuleId = run.Change.ModuleId,
        Operation = run.Change.Operation,
        Target = run.Change.Target,
        DisplayName = run.Change.Target.ValueName,
        Risk = run.Change.Risk,
        RollbackKind = run.Change.Rollback,
        RequiredPrivilege = run.Change.Scope == ChangeScope.Machine ? RequiredPrivilege.Admin : RequiredPrivilege.User,
        Before = run.Before?.State,
        After = run.After,
        State = run.State,
        Error = run.Error,
        AppliedAt = run.AppliedAt,
    };
}
