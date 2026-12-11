using Nimbus.Engine.Model;

namespace Nimbus.Engine.Transactions;

/// <summary>항목 하나의 실행 기록. 상태는 <see cref="TransitionTo"/>로만 바꾼다.</summary>
public sealed class ItemRun(PlannedChange change)
{
    public PlannedChange Change { get; } = change;
    public ItemState State { get; private set; } = ItemState.Planned;
    public BackupRecord? Before { get; internal set; }
    public TargetState? After { get; internal set; }
    public ItemError? Error { get; internal set; }
    public DateTimeOffset? AppliedAt { get; internal set; }

    public string ItemId => Change.ItemId;

    public void TransitionTo(ItemState next)
    {
        ItemStateMachine.EnsureTransition(ItemId, State, next);
        State = next;
    }
}
