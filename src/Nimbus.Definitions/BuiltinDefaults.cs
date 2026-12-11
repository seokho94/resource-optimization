namespace Nimbus.Definitions;

/// <summary>정의 파일을 하나도 쓸 수 없을 때의 코드 내장 기본값. 가장 안전한 사용자 임시 폴더 규칙 하나만 둔다.</summary>
public static class BuiltinDefaults
{
    public const string Version = "2000.01.01";

    public static CleanupRulesFile CleanupRules { get; } = new(
        SchemaVersion: DefinitionLoader.SupportedSchemaVersion,
        Name: DefinitionLoader.DefinitionName,
        Version: Version,
        IssuedAt: new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
        MinAppVersion: "1.0.0",
        Rules:
        [
            new CleanupRule(
                Id: "temp.user",
                Revision: 1,
                ModuleId: "F-02",
                Group: "userTemp",
                Scope: "user",
                Root: "UserTemp",
                Paths: [""],
                Filters: new RuleFilters(MinAgeHours: 24, MaxDepth: 16, DeleteEmptyDirectories: true),
                Risk: "low",
                DefaultSelected: true,
                Schedulable: true,
                Text: new RuleText(
                    new RuleLocalizedText("사용자 임시 파일", "앱이 작업 중에 만들고 지우지 않은 파일입니다. 24시간 안에 바뀐 파일은 남깁니다."),
                    new RuleLocalizedText("User temporary files", "Files apps created and left behind. Files changed in the last 24 hours are kept."))),
        ]);
}
