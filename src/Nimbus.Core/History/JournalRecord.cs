using System.Text.Json.Serialization;

namespace Nimbus.Core.History;

/// <summary>저널(history\journal\sessionId.jsonl) 한 줄. architecture.md 5.3.2.</summary>
public sealed record JournalRecord
{
    public required long Seq { get; init; }

    [JsonPropertyName("t")]
    public required DateTimeOffset Time { get; init; }

    [JsonPropertyName("ev")]
    public required JournalEvent Event { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PlanHash { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ItemId { get; init; }
    /// <summary>prepared에만 기록한다. 중단 세션 복구 시 현재 값을 읽을 대상(After는 이때 '예상 변경 후 값').</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TargetRef? Target { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StateSnapshot? Before { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StateSnapshot? After { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ItemError? Error { get; init; }
}
