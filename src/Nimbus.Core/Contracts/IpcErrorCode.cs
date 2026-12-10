using System.Text.Json.Serialization;
using Nimbus.Core.Serialization;

namespace Nimbus.Core.Contracts;

/// <summary>IPC 응답의 오류 코드.</summary>
[JsonConverter(typeof(StrictEnumConverter<IpcErrorCode>))]
public enum IpcErrorCode
{
    /// <summary>형식이 잘못된 메시지(JSON 오류, 알 수 없는 필드, 필수 필드 누락).</summary>
    InvalidRequest,
    /// <summary>화이트리스트에 없는 명령.</summary>
    UnknownCommand,
    /// <summary>seq가 1씩 증가하지 않음.</summary>
    SequenceViolation,
    /// <summary>메시지가 <see cref="IpcLimits.MaxMessageBytes"/>를 초과.</summary>
    MessageTooLarge,
    /// <summary>세션 토큰 불일치 또는 Hello 이전 요청.</summary>
    Unauthorized,
    /// <summary>프로토콜 버전 불일치.</summary>
    ProtocolMismatch,
    /// <summary>허용 루트 밖 대상, 보호 목록, 정책 잠금.</summary>
    PolicyViolation,
    /// <summary>targetId를 재해석할 수 없음.</summary>
    TargetNotFound,
    /// <summary>운영체제가 권한을 거부.</summary>
    PermissionDenied,
    /// <summary>적용 중 실패(보상 완료 여부는 응답 페이로드 참고).</summary>
    OperationFailed,
    /// <summary>롤백 실패. 수동 복구 필요.</summary>
    RollbackFailed,
    Cancelled,
    Internal,
}
