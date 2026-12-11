using System.Text.Json.Serialization;

namespace Nimbus.Core.History;

/// <summary>이력 스키마 버전.</summary>
public static class HistorySchema
{
    public const int CurrentVersion = 1;
}

/// <summary>세션 파일(history\sessions\yyyyMMdd\sessionId.json). architecture.md 5.3.1.</summary>
public sealed record SessionRecord
{
    public required int SchemaVersion { get; init; }

    /// <summary>ULID. 시스템 범위 세션은 같은 ID에 -m 접미사를 붙인다.</summary>
    public required string SessionId { get; init; }
    public required SessionScope Scope { get; init; }
    public string? LinkedSessionId { get; init; }
    public required SessionTrigger Trigger { get; init; }
    public required SessionKind Kind { get; init; }
    public string? RollbackOf { get; init; }
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>중단된 세션이면 null.</summary>
    public DateTimeOffset? EndedAt { get; init; }
    public required string AppVersion { get; init; }
    public required string OsBuild { get; init; }
    public string? OsEdition { get; init; }
    public bool IsManagedPc { get; init; }
    public string? PlanHash { get; init; }
    public RestorePointInfo? RestorePoint { get; init; }
    public FreeSpaceInfo? FreeSpace { get; init; }

    /// <summary>F-18 효과 리포트용 적용 전후 상태 스냅숏(F-16·F-22). 없으면 null.</summary>
    public HealthSnapshotPair? Health { get; init; }
    public SessionResult? Result { get; init; }
    public required IReadOnlyList<ItemRecord> Items { get; init; }
}

public sealed record RestorePointInfo
{
    public long? SequenceNumber { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public required RestorePointStatus Status { get; init; }
}

public sealed record FreeSpaceInfo
{
    public required string Volume { get; init; }
    public required long BeforeBytes { get; init; }
    public required long AfterBytes { get; init; }
}

public sealed record SessionResult
{
    public required int Succeeded { get; init; }
    public required int Skipped { get; init; }
    public required int Failed { get; init; }
    public required int NeedsAttention { get; init; }
}

/// <summary>세션 안의 항목 하나. 변경 전·후 값은 롤백에 쓰인다.</summary>
public sealed record ItemRecord
{
    public required string ItemId { get; init; }

    /// <summary>기능 ID(예: F-06).</summary>
    public required string ModuleId { get; init; }
    public required string Operation { get; init; }
    public required TargetRef Target { get; init; }
    public string? DisplayName { get; init; }
    public required RiskLevel Risk { get; init; }
    public required RollbackKind RollbackKind { get; init; }
    public required RequiredPrivilege RequiredPrivilege { get; init; }
    public StateSnapshot? Before { get; init; }
    public StateSnapshot? After { get; init; }
    public required ItemState State { get; init; }
    public ItemError? Error { get; init; }
    public DateTimeOffset? AppliedAt { get; init; }
}

public sealed record ItemError
{
    public required string Code { get; init; }
    public string? Message { get; init; }
}

/// <summary>변경 대상. 유형에 따라 쓰는 필드가 다르다(나머지는 생략).</summary>
public sealed record TargetRef
{
    public required TargetType Type { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Hive { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? View { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Key { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ValueName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ServiceName { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TaskPath { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PackageId { get; init; }
}

/// <summary>
/// 대상 유형별 백업 레코드(5.3.3). 유형에 맞는 필드만 채운다.
/// <see cref="Data"/>는 항상 문자열이다(REG_DWORD·QWORD는 10진수 텍스트, 나머지는 원시 바이트 base64).
/// 삭제형은 <see cref="FileCount"/>·<see cref="TotalBytes"/>·<see cref="SampleCount"/>만 기록하고 경로 목록은 남기지 않는다.
/// </summary>
public sealed record StateSnapshot
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Exists { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Kind { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Data { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? StartType { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? DelayedAutoStart { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? TriggerStart { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CurrentState { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ImagePathSha256 { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Enabled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TaskXmlSha256 { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PreviousVersion { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? FileCount { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? TotalBytes { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SampleCount { get; init; }
}
