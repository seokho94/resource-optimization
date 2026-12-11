// 설계 근거: docs/design/architecture.md 6.3.3(중단된 세션 복구), 6.3.4(외부 변경 감지).
namespace Nimbus.Engine.Recovery;

/// <summary>중단 세션 항목의 현재 상태 판정.</summary>
public enum InterruptedItemStatus
{
    /// <summary>현재 값 = 변경 후 값. 적용됐지만 검증되지 않았다.</summary>
    Applied,

    /// <summary>현재 값 = 변경 전 값. 적용되지 않았다.</summary>
    NotApplied,

    /// <summary>현재 값이 전·후 어느 쪽과도 다르다. 사용자나 다른 프로그램이 이미 바꿨다.</summary>
    ExternallyChanged,

    /// <summary>현재 값을 읽지 못했거나 변경 전 값 기록이 없어 판정할 수 없다.</summary>
    Unknown,
}

/// <summary>복구 제안. 어느 경우에도 자동 롤백하지 않는다(설정 변경은 사용자 확인 후에만).</summary>
public enum RecoverySuggestion
{
    /// <summary>롤백 버튼을 제공할 수 있다.</summary>
    Rollbackable,

    /// <summary>되돌릴 것이 없거나 되돌릴 수 없다.</summary>
    NotRollbackable,

    /// <summary>사용자 확인이 필요하다(외부 변경·판정 불가).</summary>
    NeedsConfirmation,
}

public sealed record InterruptedItem(
    string ItemId,
    TargetRef? Target,
    InterruptedItemStatus Status,
    RecoverySuggestion Suggestion,
    TargetState? Before,
    TargetState? Expected,
    TargetState? Current);

public sealed record InterruptedSession(string SessionId, IReadOnlyList<InterruptedItem> Items)
{
    public bool NeedsRecovery => Items.Count > 0;
}

/// <summary>대상의 현재 상태를 읽는 읽기 전용 함수. 읽지 못하면 null.</summary>
public delegate Task<TargetState?> ReadCurrentState(TargetRef target, CancellationToken ct);

/// <summary>
/// sessionEnded가 없는 저널을 항목별로 판정한다. 읽기만 하며 어떤 값도 바꾸지 않는다.
/// 최종 이벤트(applied 이후)가 없는 항목, 즉 prepared 또는 applied에서 끊긴 항목만 대상이다.
/// </summary>
public static class InterruptedSessionAnalyzer
{
    public static bool IsInterrupted(IReadOnlyList<JournalRecord> records) =>
        records.Count > 0 && records.All(r => r.Event != JournalEvent.SessionEnded);

    public static async Task<InterruptedSession?> AnalyzeAsync(
        string sessionId, IReadOnlyList<JournalRecord> records, ReadCurrentState read, CancellationToken ct)
    {
        if (!IsInterrupted(records))
        {
            return null;
        }

        var items = new List<InterruptedItem>();
        foreach (var group in records.Where(r => r.ItemId is not null).GroupBy(r => r.ItemId!))
        {
            var ordered = group.OrderBy(r => r.Seq).ToList();
            var last = ordered[^1].Event;
            if (last is not (JournalEvent.Prepared or JournalEvent.Applied))
            {
                continue;
            }

            var prepared = ordered.FirstOrDefault(r => r.Event == JournalEvent.Prepared);
            var applied = ordered.LastOrDefault(r => r.Event == JournalEvent.Applied);
            var target = prepared?.Target;
            var before = prepared?.Before;
            var expected = prepared?.After ?? applied?.After;

            TargetState? current = null;
            if (target is not null)
            {
                try { current = await read(target, ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException) { }
            }

            items.Add(Classify(group.Key, target, before, expected, current));
        }

        return new InterruptedSession(sessionId, items);
    }

    internal static InterruptedItem Classify(string itemId, TargetRef? target, TargetState? before, TargetState? expected, TargetState? current)
    {
        // 현재 값을 읽지 못하거나 기준 값이 없으면 판정할 수 없다 → 확인 필요.
        if (current is null || before is null)
        {
            return new(itemId, target, InterruptedItemStatus.Unknown, RecoverySuggestion.NeedsConfirmation, before, expected, current);
        }

        if (StateComparer.Matches(before, current))
        {
            return new(itemId, target, InterruptedItemStatus.NotApplied, RecoverySuggestion.NotRollbackable, before, expected, current);
        }

        if (expected is not null && StateComparer.Matches(expected, current))
        {
            return new(itemId, target, InterruptedItemStatus.Applied, RecoverySuggestion.Rollbackable, before, expected, current);
        }

        return new(itemId, target, InterruptedItemStatus.ExternallyChanged, RecoverySuggestion.NeedsConfirmation, before, expected, current);
    }
}

/// <summary>스냅숏 비교. 기대 값에서 채워진 필드만 현재 값과 비교한다(읽기 쪽이 추가 필드를 채워도 같은 값으로 본다).</summary>
public static class StateComparer
{
    public static bool Matches(TargetState expected, TargetState current)
    {
        // 존재하지 않음끼리는 나머지 필드를 보지 않는다.
        if (expected.Exists == false)
        {
            return current.Exists == false;
        }

        return Eq(expected.Exists, current.Exists)
            && Eq(expected.Kind, current.Kind)
            && Eq(expected.Data, current.Data)
            && Eq(expected.StartType, current.StartType)
            && Eq(expected.DelayedAutoStart, current.DelayedAutoStart)
            && Eq(expected.TriggerStart, current.TriggerStart)
            && Eq(expected.CurrentState, current.CurrentState)
            && Eq(expected.ImagePathSha256, current.ImagePathSha256)
            && Eq(expected.Enabled, current.Enabled)
            && Eq(expected.TaskXmlSha256, current.TaskXmlSha256)
            && Eq(expected.PreviousVersion, current.PreviousVersion);
    }

    private static bool Eq(object? expected, object? current) => expected is null || Equals(expected, current);
}
