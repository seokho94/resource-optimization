namespace Nimbus.Definitions;

/// <summary>descriptions 정의 파일(스키마 v1)의 읽기 모델(F-08 설명 DB). 스키마 검증을 통과한 뒤에만 만들어진다.</summary>
public sealed record DescriptionsFile(
    int SchemaVersion,
    string Name,
    string Version,
    DateTimeOffset IssuedAt,
    string MinAppVersion,
    IReadOnlyList<DescriptionEntry> Entries,
    IReadOnlyList<string>? Notes = null);

public sealed record DescriptionEntry(
    string Id,
    DescriptionMatch Match,
    DescriptionText Text,
    string Recommendation,
    DescriptionSource Source);

/// <summary>매칭 키. 실행 파일명 또는 경로 패턴 중 하나는 반드시 있고, 게시자는 있으면 추가 조건이다.</summary>
public sealed record DescriptionMatch(
    IReadOnlyList<string>? ExecutableNames = null,
    IReadOnlyList<string>? Publishers = null,
    IReadOnlyList<string>? PathPatterns = null);

public sealed record DescriptionText(DescriptionLocalized Ko, DescriptionLocalized En);

public sealed record DescriptionLocalized(string Name, string Description);

public sealed record DescriptionSource(string Url, string VerifiedAt, string Verification);
