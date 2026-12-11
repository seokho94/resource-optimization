// 설계 근거: docs/design/architecture.md 6.3.4. 자동 재적용하지 않는다(N12).
using Nimbus.Core.History;

namespace Nimbus.Engine.Recovery;

public sealed record ExternalChange(string SessionId, string ItemId, TargetRef Target, TargetState Expected, TargetState? Current);

public static class ExternalChangeDetector
{
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromDays(90);

    /// <summary>최근 기간의 verified 항목 현재 값이 기록된 after와 다르면 외부 변경으로 보고한다. 읽기만 한다.</summary>
    public static async Task<IReadOnlyList<ExternalChange>> DetectAsync(
        IEnumerable<SessionRecord> sessions, ReadCurrentState read, DateTimeOffset now, TimeSpan window, CancellationToken ct)
    {
        var changes = new List<ExternalChange>();
        foreach (var session in sessions.Where(s => now - s.StartedAt <= window))
        {
            foreach (var item in session.Items.Where(i => i.State == ItemState.Verified && i.After is not null))
            {
                TargetState? current = null;
                try { current = await read(item.Target, ct).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException) { }

                if (current is null || !StateComparer.Matches(item.After!, current))
                {
                    changes.Add(new ExternalChange(session.SessionId, item.ItemId, item.Target, item.After!, current));
                }
            }
        }

        return changes;
    }
}
