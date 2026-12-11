namespace Nimbus.Engine.Transactions;

/// <summary>
/// 저널 기록기. Append가 정상 반환하면 디스크에 flush된 것으로 본다(C5). 실패는 예외로 알린다.
/// Engine은 Storage를 참조하지 않으므로 호스트가 HistoryStore.AppendJournal을 감싸 구현한다.
/// </summary>
public interface IJournal
{
    void Append(JournalRecord record);
}
