using Nimbus.Definitions;

namespace Nimbus.Modules.Cleanup;

/// <summary>
/// 정리 모듈이 쓰는 규칙 집합. 처음에는 코드 내장 기본값이고, 호스트가 서명 검증을 마친 정의 파일을 읽으면 <see cref="Use"/>로 바꾼다.
/// 어떤 규칙 집합이든 <see cref="CleanupRulesPolicyChecker"/>를 통과해야 쓰인다(통과하지 못하면 이전 집합을 그대로 둔다).
/// </summary>
public static class CleanupRuleCatalog
{
    private static CleanupRulesFile _current = BuiltinDefaults.CleanupRules;

    public static CleanupRulesFile Current => Volatile.Read(ref _current);

    /// <summary>정책 검사를 통과한 집합만 받아들인다. 위반 목록을 돌려주며 비어 있으면 적용된 것이다.</summary>
    public static IReadOnlyList<string> Use(CleanupRulesFile rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var errors = CleanupRulesPolicyChecker.Check(rules);
        if (errors.Count == 0)
        {
            Volatile.Write(ref _current, rules);
        }

        return errors;
    }
}
