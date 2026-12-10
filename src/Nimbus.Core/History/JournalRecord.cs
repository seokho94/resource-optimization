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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StateSnapshot? Before { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public StateSnapshot? After { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ItemError? Error { get; init; }
}
