// 설계 근거: docs/design/architecture.md 4.2절(항목 상태 머신).
namespace Nimbus.Engine.Transactions;

public sealed class InvalidItemTransitionException(string itemId, ItemState from, ItemState to)
    : InvalidOperationException($"항목 {itemId}: 허용되지 않는 상태 전이 {from} → {to}")
{
    public string ItemId { get; } = itemId;
    public ItemState From { get; } = from;
    public ItemState To { get; } = to;
}

/// <summary>허용 전이 표. 표에 없는 전이는 <see cref="InvalidItemTransitionException"/>으로 막는다.</summary>
public static class ItemStateMachine
{
    private static readonly Dictionary<ItemState, ItemState[]> Allowed = new()
    {
        [ItemState.Planned] = [ItemState.Skipped, ItemState.Prepared, ItemState.Failed],
        // Failed: Apply가 실패 결과(변경 없음)를 반환한 경우. Compensating: 변경 중 예외.
        [ItemState.Prepared] = [ItemState.Applied, ItemState.Compensating, ItemState.Failed],
        [ItemState.Applied] = [ItemState.Verified, ItemState.Compensating],
        [ItemState.Compensating] = [ItemState.RolledBack, ItemState.NeedsAttention],
        // 사용자 롤백(RollbackKind.None 항목은 호출 측에서 막는다).
        [ItemState.Verified] = [ItemState.RolledBack],
        [ItemState.Skipped] = [],
        [ItemState.Failed] = [],
        [ItemState.RolledBack] = [],
        [ItemState.NeedsAttention] = [],
    };

    public static bool CanTransition(ItemState from, ItemState to) => Array.IndexOf(Allowed[from], to) >= 0;

    public static bool IsTerminal(ItemState state) => Allowed[state].Length == 0;

    public static void EnsureTransition(string itemId, ItemState from, ItemState to)
    {
        if (!CanTransition(from, to)) throw new InvalidItemTransitionException(itemId, from, to);
    }
}
