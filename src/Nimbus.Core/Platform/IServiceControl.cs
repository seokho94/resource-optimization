namespace Nimbus.Core.Platform;

public enum ServiceRunState
{
    Unknown,
    Stopped,
    StartPending,
    StopPending,
    Running,
    ContinuePending,
    PausePending,
    Paused,
}

public enum ServiceStartType
{
    Unknown,
    Boot,
    System,
    Automatic,
    AutomaticDelayed,
    Manual,
    Disabled,
}

/// <summary>서비스 현재 상태와 시작 유형.</summary>
public sealed record ServiceStatus(string Name, ServiceRunState State, ServiceStartType StartType);

/// <summary>서비스 조회 추상화(읽기 전용). 서비스가 없거나 열 수 없으면 null. 구현은 Nimbus.Platform.Windows.</summary>
public interface IServiceControl
{
    ServiceStatus? Query(string serviceName);
}
