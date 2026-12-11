namespace Nimbus.Definitions;

/// <summary>정의 파일을 거부한 이유. 로더 검증 순서(서명 → 해시 → 버전 호환 → 스키마 → L1·L2 → 롤백)와 같다.</summary>
public enum DefinitionRejection
{
    Unreadable,
    SignatureInvalid,
    UnknownKey,
    HashMismatch,
    UnsupportedSchemaVersion,
    AppTooOld,
    SchemaViolation,
    PolicyViolation,
    VersionRollback,
}

public sealed class DefinitionRejectedException(DefinitionRejection reason, string message) : Exception(message)
{
    public DefinitionRejection Reason { get; } = reason;
}

/// <summary>후보 하나가 거부된 기록.</summary>
public sealed record DefinitionRejectionRecord(string Label, DefinitionRejection Reason, string Message);
