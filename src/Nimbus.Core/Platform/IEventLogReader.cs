namespace Nimbus.Core.Platform;

/// <summary>조회할 수 있는 이벤트 로그 채널(고정 목록).</summary>
public enum EventLogChannel
{
    System,
    Application,
}

public enum EventLogLevel
{
    Unknown,
    Critical,
    Error,
    Warning,
    Information,
    Verbose,
}

/// <summary>이벤트 한 건의 메타데이터. 메시지 본문은 읽지 않는다(개인 정보·속도).</summary>
public sealed record EventLogEntry(long RecordId, int EventId, string Provider, DateTime TimeUtc, EventLogLevel Level, EventLogChannel Channel);

/// <summary>F-22용 이벤트 조회 조건.</summary>
public sealed record EventLogQuery(
    EventLogChannel Channel,
    IReadOnlyList<int> EventIds,
    DateTime SinceUtc,
    string? Provider = null,
    int MaxResults = 100);

/// <summary>이벤트 로그 읽기 추상화. 최신순으로 돌려준다. 채널을 열 수 없으면 빈 목록. 구현은 Nimbus.Platform.Windows.</summary>
public interface IEventLogReader
{
    IReadOnlyList<EventLogEntry> Query(EventLogQuery query);
}

/// <summary>F-22가 찾는 이벤트 조건 모음.</summary>
public static class EventLogQueries
{
    /// <summary>예기치 않은 종료: Kernel-Power 41, EventLog 6008.</summary>
    public static EventLogQuery UnexpectedShutdown(DateTime sinceUtc, int max = 50) =>
        new(EventLogChannel.System, [41, 6008], sinceUtc, null, max);

    /// <summary>디스크 오류: disk 7·11·51, Ntfs 55.</summary>
    public static EventLogQuery DiskErrors(DateTime sinceUtc, int max = 50) =>
        new(EventLogChannel.System, [7, 11, 51, 55], sinceUtc, null, max);

    /// <summary>앱 충돌: Application Error 1000.</summary>
    public static EventLogQuery AppCrashes(DateTime sinceUtc, int max = 200) =>
        new(EventLogChannel.Application, [1000], sinceUtc, "Application Error", max);
}
