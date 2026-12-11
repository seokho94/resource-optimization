using Nimbus.Core.History;
using Nimbus.Engine.Transactions;

namespace Nimbus.Storage.Sessions;

/// <summary><see cref="IJournal"/>을 <see cref="HistoryStore.AppendJournal"/>로 구현한다. 항목마다 append + flush(C5).</summary>
public sealed class HistoryJournal(HistoryStore store, string sessionId) : IJournal
{
    public void Append(JournalRecord record) => store.AppendJournal(sessionId, record);
}
