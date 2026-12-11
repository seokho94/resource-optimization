using System.IO;
using Nimbus.Core.History;
using Nimbus.Modules.Health;
using Nimbus.Storage;

namespace Nimbus.Ui.Services;

/// <summary>홈 대시보드(S-02)가 읽는 상태 원본. 읽기 전용이며 실패해도 홈이 열리도록 null/빈 값을 돌려준다.</summary>
public interface IHomeStatusSource
{
    /// <summary>현재 시스템 상태(F-16·F-22). 읽지 못하면 null.</summary>
    HealthSnapshot? CaptureHealth();

    /// <summary>가장 최근 적용 세션(되돌리기 세션 제외). 없으면 null.</summary>
    SessionRecord? LastApplySession();
}

/// <summary>S7 수집기와 사용자 범위 이력 저장소를 읽는 실제 구현.</summary>
public sealed class HomeStatusSource(HealthSnapshotCollector collector, HistoryStore history) : IHomeStatusSource
{
    public HealthSnapshot? CaptureHealth()
    {
        try
        {
            return collector.Collect();
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    public SessionRecord? LastApplySession()
    {
        SessionRecord? latest = null;
        foreach (var file in history.ListSessionFiles())
        {
            try
            {
                var session = history.ReadSession(file);
                if (session.Kind == SessionKind.Apply && (latest is null || session.StartedAt > latest.StartedAt))
                {
                    latest = session;
                }
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or NotSupportedException)
            {
                // 읽을 수 없는 기록은 건너뛴다. 정리는 이력 보존 절차가 맡는다.
            }
        }

        return latest;
    }
}

/// <summary>상태 원본이 없을 때(테스트·초기 구성) 쓰는 빈 구현.</summary>
public sealed class EmptyHomeStatusSource : IHomeStatusSource
{
    public HealthSnapshot? CaptureHealth() => null;

    public SessionRecord? LastApplySession() => null;
}
