using System.Text.Json.Serialization;

namespace Nimbus.Definitions;

/// <summary>cleanup-rules 정의 파일(스키마 v1)의 읽기 모델. 스키마 검증을 통과한 뒤에만 만들어진다.</summary>
public sealed record CleanupRulesFile(
    int SchemaVersion,
    string Name,
    string Version,
    DateTimeOffset IssuedAt,
    string MinAppVersion,
    IReadOnlyList<CleanupRule> Rules);

public sealed record CleanupRule(
    string Id,
    int Revision,
    string ModuleId,
    string Group,
    string Scope,
    string Root,
    IReadOnlyList<string> Paths,
    RuleFilters Filters,
    string Risk,
    bool DefaultSelected,
    bool Schedulable,
    RuleText Text,
    RuleProfiles? Profiles = null,
    RuleApp? App = null,
    RuleRequiresClosed? RequiresClosed = null,
    RuleOs? Os = null);

public sealed record RuleProfiles(string Kind, string Base);

public sealed record RuleFilters(
    int MinAgeHours,
    IReadOnlyList<string>? Include = null,
    IReadOnlyList<string>? Exclude = null,
    bool Recursive = true,
    int MaxDepth = 8,
    bool DeleteEmptyDirectories = false);

public sealed record RuleApp(string Name, RuleAppDetect? Detect = null);

public sealed record RuleAppDetect(IReadOnlyList<string>? AnyPathExists = null, string? UninstallDisplayNamePrefix = null);

public sealed record RuleRequiresClosed(IReadOnlyList<string>? ProcessNames = null, IReadOnlyList<string>? LockFiles = null);

public sealed record RuleOs(int? MinBuild = null, int? MaxBuild = null);

public sealed record RuleText(RuleLocalizedText Ko, RuleLocalizedText En);

public sealed record RuleLocalizedText(string Name, string Description, string? Caution = null);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(CleanupRulesFile))]
[JsonSerializable(typeof(RegistryMapFile))]
[JsonSerializable(typeof(DescriptionsFile))]
[JsonSerializable(typeof(CpuSupportFile))]
[JsonSerializable(typeof(HealthThresholdsFile))]
[JsonSerializable(typeof(SafetySwitchFile))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class DefinitionsJsonContext : JsonSerializerContext;
