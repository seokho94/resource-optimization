namespace Nimbus.Core.History;

/// <summary>
/// 시스템 상태 스냅숏(F-16 요약 + F-22 안정성 지표). 적용 전후 한 쌍을 세션에 저장해 F-18 효과 리포트 데이터로 쓴다.
/// 안정성 건수는 이벤트 로그를 읽지 못하면 null(0건과 구분한다).
/// </summary>
public sealed record HealthSnapshot
{
    public required DateTimeOffset CapturedAt { get; init; }
    public required string SystemVolume { get; init; }
    public required long DiskFreeBytes { get; init; }
    public required long DiskTotalBytes { get; init; }
    public required long MemoryTotalBytes { get; init; }
    public required long MemoryAvailableBytes { get; init; }
    public required int StartupItemCount { get; init; }
    public required long UptimeSeconds { get; init; }

    /// <summary>안정성 집계 기간(일).</summary>
    public required int StabilityWindowDays { get; init; }
    public int? UnexpectedShutdowns { get; init; }
    public int? DiskErrors { get; init; }
    public int? AppCrashes { get; init; }
}

/// <summary>세션에 저장하는 적용 전후 상태 스냅숏. 적용 전에 <see cref="Before"/>, 끝난 뒤 <see cref="After"/>를 채운다.</summary>
public sealed record HealthSnapshotPair
{
    public HealthSnapshot? Before { get; init; }
    public HealthSnapshot? After { get; init; }
}
