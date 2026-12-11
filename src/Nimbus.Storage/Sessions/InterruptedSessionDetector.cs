using Nimbus.Engine.Recovery;

namespace Nimbus.Storage.Sessions;

/// <summary>
/// 시작 시 sessionEnded 없는 저널을 찾아 복구 필요 플래그를 세우고 항목별 상태·복구 제안을 만든다(architecture.md 6.3.3).
/// 읽기와 플래그 기록만 한다. 값을 되돌리는 일은 하지 않는다.
/// </summary>
public static class InterruptedSessionDetector
{
    public static async Task<IReadOnlyList<InterruptedSession>> DetectAsync(
        HistoryStore store, ReadCurrentState read, CancellationToken ct)
    {
        var result = new List<InterruptedSession>();
        foreach (var sessionId in store.FindInterruptedJournals())
        {
            var records = store.ReadJournal(sessionId).Records;
            var session = await InterruptedSessionAnalyzer.AnalyzeAsync(sessionId, records, read, ct).ConfigureAwait(false);
            if (session is null)
            {
                continue;
            }

            store.MarkRecoveryNeeded(sessionId);
            result.Add(session);
        }

        return result;
    }
}
