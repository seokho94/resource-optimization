// 설계 근거: docs/design/modules.md 2.2절(ScanResult · ScanItem).
using Nimbus.Engine.Abstractions;

namespace Nimbus.Engine.Model;

/// <summary>사용자 노출 문자열의 리소스 키(M-7, C12). 모듈은 번역된 문자열을 만들지 않는다.</summary>
public readonly record struct ResourceKey(string Value)
{
    public override string ToString() => Value;
}

public enum ScanStatus { Completed, Partial, TimedOut, Cancelled, NotApplicable, Failed }

public sealed record ScanResult(
    int SchemaVersion,
    string ModuleId,
    DateTimeOffset ScannedAt,
    string OsBuild,
    string? DefinitionsVersion,
    ScanStatus Status,
    IReadOnlyList<ScanItem> Items,
    ScanCoverage Coverage,
    IReadOnlyList<ScanIssue> Issues)
{
    public const int CurrentSchemaVersion = 1;
}

public sealed record ScanCoverage(int SkippedPathCount, bool ElevatedPartIncluded, long? ElevatedOnlyEstimateBytes);

/// <summary>시간 초과·접근 거부 요약. 사용자 문구는 리소스 키로 전달한다.</summary>
public sealed record ScanIssue(string Code, ResourceKey MessageKey, string? TargetId);

public sealed record ScanItem(
    string TargetId,
    TargetRef Target,
    ResourceKey DisplayNameKey,
    string? DisplayNameLiteral,
    string? DescriptionId,
    ChangeScope Scope,
    RiskLevel Risk,
    RollbackKind Rollback,
    bool DefaultSelected,
    TargetState? Current,
    TargetState? Proposed,
    long? EstimatedBytes,
    int? ItemCount,
    IReadOnlyList<string> Badges,
    string Fingerprint,
    IReadOnlyDictionary<string, string>? Details = null);
