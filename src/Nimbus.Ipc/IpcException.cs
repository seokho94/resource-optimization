using Nimbus.Core.Contracts;

namespace Nimbus.Ipc;

/// <summary>IPC 인증·프로토콜 실패 분류. <see cref="None"/>이면 정상 종료.</summary>
public enum IpcFailure
{
    None,
    /// <summary>P-1. 파이프 상대 PID가 기대값과 다름.</summary>
    PidMismatch,
    /// <summary>P-2. 프로세스 생성 시각이 기대값과 다름(PID 재사용).</summary>
    CreationTimeMismatch,
    /// <summary>P-3.</summary>
    SessionMismatch,
    /// <summary>P-5.</summary>
    ElevationMismatch,
    ProcessUnavailable,
    /// <summary>P-6·P-7. <see cref="Nimbus.Core.Trust.IBinaryTrustVerifier"/>가 거부.</summary>
    TrustFailed,
    /// <summary>P-8.</summary>
    TokenMismatch,
    ProtocolMismatch,
    /// <summary>형식·seq·크기·화이트리스트 위반.</summary>
    ProtocolViolation,
    Timeout,
    /// <summary>연결이 예고 없이 끊김.</summary>
    Disconnected,
}

/// <summary>IPC 실패. <see cref="ErrorCode"/>는 프로토콜 위반일 때 상대에게 알릴 코드.</summary>
public sealed class IpcException(IpcFailure failure, string message, IpcErrorCode? errorCode = null) : Exception(message)
{
    public IpcFailure Failure { get; } = failure;

    public IpcErrorCode? ErrorCode { get; } = errorCode;
}
