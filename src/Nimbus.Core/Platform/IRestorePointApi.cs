namespace Nimbus.Core.Platform;

/// <summary><c>SRSetRestorePointW</c> 응답을 정책이 쓰는 범주로 나눈 값.</summary>
public enum RestorePointApiStatus
{
    /// <summary>복원 지점이 만들어졌다(순번이 있다).</summary>
    Created,

    /// <summary>시스템 보호가 꺼져 있다(<c>ERROR_SERVICE_DISABLED</c>).</summary>
    SystemProtectionDisabled,

    /// <summary>24시간 빈도 제한으로 생성이 건너뛰어졌다(성공 응답이지만 순번이 0).</summary>
    FrequencyLimited,

    /// <summary>그 밖의 실패.</summary>
    Failed,
}

public sealed record RestorePointApiResult(RestorePointApiStatus Status, long SequenceNumber, int ErrorCode);

/// <summary>시스템 복원 지점 API 추상화(F-21). 구현은 상승 작업자 쪽 Nimbus.Platform.Windows.</summary>
public interface IRestorePointApi
{
    /// <summary><c>BEGIN_SYSTEM_CHANGE</c>(<c>MODIFY_SETTINGS</c>). 예외 대신 결과 상태로 돌려준다.</summary>
    RestorePointApiResult Begin(string description);

    /// <summary><c>END_SYSTEM_CHANGE</c>. 배치가 끝나면 <see cref="Begin"/>이 돌려준 순번으로 호출한다.</summary>
    RestorePointApiResult End(long sequenceNumber);
}
