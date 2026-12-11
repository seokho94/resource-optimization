// 설계 근거: docs/design/architecture.md 4.1~4.2, 4.4절. 항목마다 Capture → 저널 prepared flush → Apply → Verify, 실패 시 보상 롤백.
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Transactions;

public sealed record SessionRunResult(IReadOnlyList<ItemRun> Items, bool Cancelled)
{
    public int Count(ItemState state) => Items.Count(i => i.State == state);
}

public sealed class SessionRunner(IOptimizationModule module, IJournal journal)
{
    private long _seq;

    /// <summary>
    /// 변경을 순서대로 실행한다. 항목 오류는 격리한다(C11). 취소하면 현재 항목까지 마치고 나머지를 Skipped로 처리한다.
    /// 세션 시작 저널을 쓰지 못하면 아무것도 적용하지 않고 예외를 던진다.
    /// </summary>
    public async Task<SessionRunResult> RunAsync(IReadOnlyList<PlannedChange> changes, string? planHash, MutationContext ctx, CancellationToken ct)
    {
        Append(ctx, JournalEvent.SessionStarted, planHash: planHash);

        var runs = new List<ItemRun>(changes.Count);
        var cancelled = false;
        foreach (var change in changes)
        {
            var run = new ItemRun(change);
            runs.Add(run);

            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                Skip(run, ctx, "E_CANCELLED");
                continue;
            }

            await RunItemAsync(run, ctx, ct).ConfigureAwait(false);
        }

        TryAppend(ctx, JournalEvent.SessionEnded);
        return new SessionRunResult(runs, cancelled);
    }

    private async Task RunItemAsync(ItemRun run, MutationContext ctx, CancellationToken ct)
    {
        var change = run.Change;

        // 1) Capture (상태를 바꾸지 않음). 실패하면 적용하지 않는다.
        try
        {
            run.Before = await module.CaptureAsync(change, ctx, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Skip(run, ctx, "E_CANCELLED");
            return;
        }
        catch (Exception ex)
        {
            Fail(run, ctx, ErrorCodes.Precondition, ex.Message);
            return;
        }

        // 2) 저널 prepared flush. 실패하면 Apply를 호출하지 않는다(C5).
        try
        {
            Append(ctx, JournalEvent.Prepared, run.ItemId, before: run.Before.State, after: change.Desired, target: change.Target);
        }
        catch (Exception ex)
        {
            Fail(run, ctx, ErrorCodes.JournalWrite, ex.Message);
            return;
        }
        run.TransitionTo(ItemState.Prepared);

        // 3) Apply. 진행 중인 항목은 중간에 끊지 않는다(4.4절 3항): 취소 토큰을 넘기지 않는다.
        ApplyOutcome outcome;
        try
        {
            outcome = await module.ApplyAsync(change, ctx, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await CompensateAsync(run, ctx, ErrorCodes.Precondition, ex.Message).ConfigureAwait(false);
            return;
        }

        if (!outcome.Success)
        {
            // M-4: 예상 가능한 실패는 변경 없음으로 본다.
            Fail(run, ctx, outcome.Error?.Code ?? ErrorCodes.Precondition, outcome.Error?.DetailCode);
            return;
        }

        run.After = outcome.After;
        run.AppliedAt = ctx.Clock.UtcNow;
        run.TransitionTo(ItemState.Applied);
        TryAppend(ctx, JournalEvent.Applied, run.ItemId, after: run.After);

        // 4) Verify. 불일치·예외면 보상 롤백.
        VerifyOutcome verify;
        try
        {
            verify = await module.VerifyAsync(change, run.Before, ctx, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await CompensateAsync(run, ctx, ErrorCodes.TargetChanged, ex.Message).ConfigureAwait(false);
            return;
        }

        if (verify.Status == VerifyStatus.Mismatch)
        {
            await CompensateAsync(run, ctx, ErrorCodes.TargetChanged, verify.DetailCode).ConfigureAwait(false);
            return;
        }

        run.TransitionTo(ItemState.Verified);
        TryAppend(ctx, JournalEvent.Verified, run.ItemId, after: verify.Observed ?? run.After);
    }

    private async Task CompensateAsync(ItemRun run, MutationContext ctx, string code, string? message)
    {
        run.Error = new ItemError { Code = code, Message = message };
        run.TransitionTo(ItemState.Compensating);

        bool ok;
        try
        {
            ok = await Compensator.CompensateItemAsync(module, run, ctx, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            ok = false;
        }

        if (ok)
        {
            run.TransitionTo(ItemState.RolledBack);
            TryAppend(ctx, JournalEvent.RolledBack, run.ItemId, error: run.Error);
        }
        else
        {
            run.TransitionTo(ItemState.NeedsAttention);
            TryAppend(ctx, JournalEvent.NeedsAttention, run.ItemId, error: run.Error);
        }
    }

    private void Fail(ItemRun run, MutationContext ctx, string code, string? message)
    {
        run.Error = new ItemError { Code = code, Message = message };
        run.TransitionTo(ItemState.Failed);
        TryAppend(ctx, JournalEvent.Failed, run.ItemId, error: run.Error);
    }

    private void Skip(ItemRun run, MutationContext ctx, string code)
    {
        run.Error = new ItemError { Code = code };
        run.TransitionTo(ItemState.Skipped);
        TryAppend(ctx, JournalEvent.Skipped, run.ItemId, error: run.Error);
    }

    private void Append(MutationContext ctx, JournalEvent ev, string? itemId = null, string? planHash = null,
        TargetState? before = null, TargetState? after = null, ItemError? error = null, TargetRef? target = null) =>
        journal.Append(new JournalRecord
        {
            Seq = ++_seq,
            Time = ctx.Clock.UtcNow,
            Event = ev,
            PlanHash = planHash,
            ItemId = itemId,
            Target = target,
            Before = before,
            After = after,
            Error = error,
        });

    /// <summary>적용 후 기록 실패는 이미 일어난 변경을 되돌릴 수 없으므로 삼킨다(prepared 저널이 복구 근거).</summary>
    private void TryAppend(MutationContext ctx, JournalEvent ev, string? itemId = null,
        TargetState? after = null, ItemError? error = null)
    {
        try { Append(ctx, ev, itemId, after: after, error: error); }
        catch (Exception) { }
    }
}
