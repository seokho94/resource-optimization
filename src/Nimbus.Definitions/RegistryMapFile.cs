namespace Nimbus.Definitions;

/// <summary>registry-map 정의 파일(스키마 v1)의 읽기 모델(F-10 OS 빌드별 매핑 표). 스키마 검증을 통과한 뒤에만 만들어진다.</summary>
public sealed record RegistryMapFile(
    int SchemaVersion,
    string Name,
    string Version,
    DateTimeOffset IssuedAt,
    string MinAppVersion,
    IReadOnlyList<RegistryMapSetting> Settings,
    IReadOnlyList<string>? Notes = null);

public sealed record RegistryMapSetting(
    string Id,
    int Revision,
    string SettingsUri,
    RegistryMapText Text,
    IReadOnlyList<RegistryMapEntry> Entries,
    IReadOnlyList<RegistryMapPolicyKey>? PolicyKeys = null);

public sealed record RegistryMapText(RegistryMapLocalized Ko, RegistryMapLocalized En);

public sealed record RegistryMapLocalized(string Name, string Description, string Loses);

/// <summary>설정 하나가 바꾸는 값 하나. 현재 빌드가 [MinBuild, MaxBuild]에 들 때만 쓴다.</summary>
public sealed record RegistryMapEntry(
    int MinBuild,
    int? MaxBuild,
    string Hive,
    string Key,
    string Value,
    string Kind,
    long Off,
    string SourceUrl,
    string VerifiedAt,
    string Verification)
{
    public bool AppliesTo(int build) => build >= MinBuild && (MaxBuild is null || build <= MaxBuild);
}

/// <summary>정책으로 고정됐는지 읽어 보는 키(읽기 전용).</summary>
public sealed record RegistryMapPolicyKey(string Hive, string Key, string Value, string SourceUrl, string VerifiedAt);
