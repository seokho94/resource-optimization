// 설계 근거: architecture.md 4.2절(Compensating), 6.3절. 롤백은 BackupRecord만 기준으로 삼는다(M-8).
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Transactions;

public sealed record ItemRollbackResult(string ItemId, RollbackOutcome Outcome, ItemState State);

public static class Compensator
{
    /// <summary>항목 하나를 변경 전으로 되돌린다. 원상태이거나 대상이 사라졌으면 성공으로 본다.</summary>
    public static async Task<bool> CompensateItemAsync(IOptimizationModule module, ItemRun run, MutationContext ctx, CancellationToken ct)
    {
        if (run.Change.Rollback == RollbackKind.None || run.Before is null) return false;
        var outcome = await RollbackAsync(module, run, ctx, ctx.SessionId, ct).ConfigureAwait(false);
        return IsSuccess(outcome.Status);
    }

    /// <summary>
    /// 세션 롤백. 적용 역순으로 Verified 항목을 되돌린다. 롤백 불가(RollbackKind.None) 항목은 건너뛰고 상태를 유지한다.
    /// 한 항목이 충돌·실패해도 나머지는 계속 진행한다.
    /// </summary>
    public static async Task<IReadOnlyList<ItemRollbackResult>> RollbackSessionAsync(
        IOptimizationModule module, IReadOnlyList<ItemRun> items, MutationContext ctx, string rollbackSessionId,
        IJournal? journal, CancellationToken ct)
    {
        var results = new List<ItemRollbackResult>();
        long seq = 0;
        for (var i = items.Count - 1; i >= 0; i--)
        {
            var run = items[i];
            if (run.State != ItemState.Verified) continue;

            RollbackOutcome outcome;
            if (run.Change.Rollback == RollbackKind.None || run.Before is null)
            {
                outcome = new RollbackOutcome(RollbackStatus.NotRollbackable, null, null);
            }
            else
            {
                try { outcome = await RollbackAsync(module, run, ctx, rollbackSessionId, ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    outcome = new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.Precondition, DetailCode: ex.Message));
                }
            }

            var ok = IsSuccess(outcome.Status);
            if (ok) run.TransitionTo(ItemState.RolledBack);
            results.Add(new ItemRollbackResult(run.ItemId, outcome, run.State));

            journal?.Append(new JournalRecord
            {
                Seq = ++seq,
                Time = ctx.Clock.UtcNow,
                Event = ok ? JournalEvent.RolledBack : JournalEvent.Failed,
                ItemId = run.ItemId,
                Error = ok ? null : new ItemError { Code = outcome.Error?.Code ?? outcome.Status.ToString() },
            });
        }
        return results;
    }

    private static bool IsSuccess(RollbackStatus s) =>
        s is RollbackStatus.RolledBack or RollbackStatus.AlreadyAtBefore or RollbackStatus.TargetGone;

    private static Task<RollbackOutcome> RollbackAsync(IOptimizationModule module, ItemRun run, MutationContext ctx, string rollbackSessionId, CancellationToken ct)
    {
        var before = run.Before!;
        var c = run.Change;
        var token = new RollbackToken(ctx.SessionId, c.ItemId, c.ModuleId, c.Scope, TargetKey(c.Target), before.Sha256, c.Rollback, ctx.Clock.UtcNow);
        var request = new RollbackRequest(token, before, run.After, ConflictResolution.StopOnConflict, rollbackSessionId);
        return module.RollbackAsync(request, ctx, ct);
    }

    private static string TargetKey(TargetRef t) =>
        string.Join('|', t.Type, t.Hive, t.View, t.Key, t.ValueName, t.ServiceName, t.TaskPath, t.PackageId);
}
