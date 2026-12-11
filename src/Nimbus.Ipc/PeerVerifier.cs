using Nimbus.Core.Platform;
using Nimbus.Core.Trust;

namespace Nimbus.Ipc;

/// <summary>파이프 상대에 대한 기대값. null인 항목은 검사하지 않는다(PID와 신뢰 검증은 항상 수행).</summary>
public sealed record PeerExpectation
{
    public required int ProcessId { get; init; }
    public int? SessionId { get; init; }
    public DateTime? CreationTimeUtc { get; init; }

    /// <summary>작업자는 true, UI는 false.</summary>
    public bool? IsElevated { get; init; }

    public required TrustPurpose Purpose { get; init; }
}

/// <summary>ADR-001 3.2절 P-1~P-3·P-5~P-7. 서버·클라이언트가 공유한다.</summary>
internal static class PeerVerifier
{
    private static readonly TimeSpan CreationTimeTolerance = TimeSpan.FromSeconds(2);

    public static void Verify(int actualPid, PeerExpectation expected, IProcessInspector inspector, IBinaryTrustVerifier verifier)
    {
        if (actualPid != expected.ProcessId)
            throw new IpcException(IpcFailure.PidMismatch, $"상대 PID {actualPid}이(가) 기대값 {expected.ProcessId}과(와) 다릅니다.");

        ProcessInfo info = inspector.Query(actualPid)
            ?? throw new IpcException(IpcFailure.ProcessUnavailable, "상대 프로세스를 조회할 수 없습니다.");

        if (expected.CreationTimeUtc is { } created
            && (info.CreationTimeUtc is not { } actualCreated || (actualCreated - created).Duration() > CreationTimeTolerance))
        {
            throw new IpcException(IpcFailure.CreationTimeMismatch, "상대 프로세스 생성 시각이 기대값과 다릅니다.");
        }

        if (expected.SessionId is { } session && info.SessionId != session)
            throw new IpcException(IpcFailure.SessionMismatch, $"상대 세션 {info.SessionId}이(가) 기대값 {session}과(와) 다릅니다.");

        if (expected.IsElevated is { } elevated && info.IsElevated != elevated)
            throw new IpcException(IpcFailure.ElevationMismatch, "상대 토큰의 상승 여부가 기대와 다릅니다.");

        TrustResult trust = verifier.VerifyProcess(actualPid, expected.Purpose);
        using (trust.PinnedHandle)
        {
            if (!trust.IsTrusted)
                throw new IpcException(IpcFailure.TrustFailed, $"상대 이미지 신뢰 검증 실패: {trust.Failure}");
        }
    }
}
