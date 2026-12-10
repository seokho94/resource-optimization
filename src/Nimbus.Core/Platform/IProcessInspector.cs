namespace Nimbus.Core.Platform;

/// <summary>프로세스 조회 결과. 프로세스가 없거나 열 수 없으면 null 필드로 돌려준다.</summary>
public sealed record ProcessInfo(
    int ProcessId,
    string? ImagePath,
    int? SessionId,
    bool? IsElevated,
    DateTime? CreationTimeUtc);

/// <summary>프로세스 이미지 경로·세션·토큰 상승 여부 조회(ADR-001 3.2절 P-2·P-3·P-5·P-6).</summary>
public interface IProcessInspector
{
    /// <summary>PID의 정보를 조회한다. 열 수 없는 항목은 null.</summary>
    ProcessInfo? Query(int processId);

    ProcessInfo QueryCurrent();
}
