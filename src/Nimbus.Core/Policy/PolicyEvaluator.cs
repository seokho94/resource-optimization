using Nimbus.Core.Paths;

namespace Nimbus.Core.Policy;

/// <summary>정의 파일의 경로 규칙 한 건. 정의 파일은 허용 루트 아래의 하위 범위·경과일만 지정할 수 있다(P-5).</summary>
/// <param name="Root">규칙이 기대는 컴파일된 허용 루트.</param>
/// <param name="RelativePath">루트 기준 상대 경로. <c>*</c>(세그먼트 전체)와 첫 세그먼트의 <c>{profile}</c>만 허용한다.</param>
/// <param name="IsMachineScope">시스템 범위(상승 작업자) 규칙인지.</param>
/// <param name="MinAgeHours">삭제 대상의 최소 경과 시간.</param>
public sealed record DefinitionPathRule(AllowedRootId Root, string RelativePath, bool IsMachineScope, int MinAgeHours);

/// <summary>
/// 보호 목록 평가기. L1 거부가 먼저이고, 그 다음 L2 허용 루트·접두어 안에 있어야 허용한다(하나라도 거부하면 거부).
/// 정의 파일 입력은 <see cref="EvaluateDefinitionRule"/>·<see cref="EvaluateDefinitionRootProposal"/>로만 들어오며
/// 범위를 좁히는 것만 허용하고 넓히려는 시도는 거부한다. OS 호출이 없는 순수 함수다.
/// </summary>
public sealed class PolicyEvaluator
{
    private const string ProfilePlaceholder = "{profile}";
    private const int MinMachineAgeHours = 24;

    private readonly AllowedRootSet _roots;

    public PolicyEvaluator(AllowedRootSet roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        _roots = roots;
    }

    /// <summary>파일·폴더 대상이 허용 루트 <paramref name="root"/> 아래(루트 자체 제외)에 있고 L1에 걸리지 않는지 평가한다.</summary>
    public PolicyDecision EvaluateFileTarget(AllowedRootId root, string path)
    {
        var normalized = PathNormalizer.Normalize(path);
        if (!normalized.IsValid)
        {
            return PolicyDecision.Deny(PolicyReasonCodes.InvalidPath);
        }

        if (L1Rules.IsDeniedPath(normalized.Path!))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.L1Path);
        }

        if (!_roots.Contains(root))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.L2RootUnavailable);
        }

        return _roots.IsWithin(root, normalized.Path!)
            ? PolicyDecision.Allowed
            : PolicyDecision.Deny(PolicyReasonCodes.L2OutsideRoot);
    }

    /// <summary>어느 허용 루트든 그 아래에 있으면 허용(작업자가 UI 요청 경로를 재검증할 때).</summary>
    public PolicyDecision EvaluateFileTarget(string path)
    {
        var normalized = PathNormalizer.Normalize(path);
        if (!normalized.IsValid)
        {
            return PolicyDecision.Deny(PolicyReasonCodes.InvalidPath);
        }

        if (L1Rules.IsDeniedPath(normalized.Path!))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.L1Path);
        }

        return _roots.TryFindContainingRoot(normalized.Path!, out _)
            ? PolicyDecision.Allowed
            : PolicyDecision.Deny(PolicyReasonCodes.L2OutsideRoot);
    }

    /// <summary>레지스트리 키 변경 대상 평가: L1 거부 → L2 허용 접두어.</summary>
    public PolicyDecision EvaluateRegistryKey(string key)
    {
        var normalized = RegistryKeyNormalizer.Normalize(key);
        if (!normalized.IsValid)
        {
            return PolicyDecision.Deny(PolicyReasonCodes.InvalidRegistryKey);
        }

        if (L1Rules.IsDeniedRegistryKey(normalized.Key!))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.L1RegistryKey);
        }

        return L2Rules.IsAllowedRegistryKey(normalized.Key!)
            ? PolicyDecision.Allowed
            : PolicyDecision.Deny(PolicyReasonCodes.L2RegistryOutsidePrefix);
    }

    /// <summary>서비스 구성 변경 대상 평가. L1 이름이면 거부한다.</summary>
    public static PolicyDecision EvaluateService(string serviceName) =>
        L1Rules.IsDeniedService(serviceName) ? PolicyDecision.Deny(PolicyReasonCodes.L1Service) : PolicyDecision.Allowed;

    /// <summary>예약 작업 변경 대상 평가. <c>\Microsoft\</c> 아래와 제품 자신의 작업은 거부한다.</summary>
    public static PolicyDecision EvaluateScheduledTask(string taskPath) =>
        L1Rules.IsDeniedScheduledTask(taskPath) ? PolicyDecision.Deny(PolicyReasonCodes.L1MicrosoftTask) : PolicyDecision.Allowed;

    /// <summary>예약 작업 사용 상태 변경 평가. <c>ScheduledDefrag</c>는 켜기만 허용하고 끄기는 거부한다(F-23).</summary>
    public static PolicyDecision EvaluateScheduledTaskChange(string taskPath, bool enable) =>
        L1Rules.IsDeniedTaskStateChange(taskPath, enable) ? PolicyDecision.Deny(PolicyReasonCodes.L1MicrosoftTask) : PolicyDecision.Allowed;

    /// <summary>외부 명령줄 평가. <c>/ResetBase</c> 등이 있으면 거부한다.</summary>
    public static PolicyDecision EvaluateCommandLine(string commandLine) =>
        L1Rules.IsDeniedCommandLine(commandLine) ? PolicyDecision.Deny(PolicyReasonCodes.L1Command) : PolicyDecision.Allowed;

    /// <summary>
    /// 정의 파일이 새 허용 루트(절대 경로)를 제안할 때의 평가. 기존 허용 루트 <paramref name="root"/>의 하위 폴더로
    /// 범위를 좁히는 경우만 허용하고, 루트 자체·루트 밖·상위 경로(넓히기)는 거부한다.
    /// </summary>
    public PolicyDecision EvaluateDefinitionRootProposal(AllowedRootId root, string proposedPath)
    {
        var normalized = PathNormalizer.Normalize(proposedPath);
        if (!normalized.IsValid)
        {
            return PolicyDecision.Deny(PolicyReasonCodes.InvalidPath);
        }

        if (L1Rules.IsDeniedPath(normalized.Path!))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.L1Path);
        }

        return _roots.IsWithin(root, normalized.Path!)
            ? PolicyDecision.Allowed
            : PolicyDecision.Deny(PolicyReasonCodes.P5WidenRoot);
    }

    /// <summary>정의 파일 경로 규칙을 로더 의미 검사(V-1~V-4, V-6)와 L1·L2로 평가한다. 하나라도 어기면 거부한다.</summary>
    public PolicyDecision EvaluateDefinitionRule(DefinitionPathRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var relative = rule.RelativePath;
        if (string.IsNullOrWhiteSpace(relative) || relative.Contains(':') || relative.Contains('%')
            || relative.StartsWith('\\') || relative.StartsWith('/'))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.V1Absolute);
        }

        var parts = relative.Replace('/', '\\').Split('\\');
        foreach (var part in parts)
        {
            if (part.Length == 0 || part is "." or "..")
            {
                return PolicyDecision.Deny(PolicyReasonCodes.V1RelativeSegment);
            }
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part == ProfilePlaceholder)
            {
                if (i != 0)
                {
                    return PolicyDecision.Deny(PolicyReasonCodes.V1Profile);
                }

                continue;
            }

            if (part.Contains('{') || part.Contains('}'))
            {
                return PolicyDecision.Deny(PolicyReasonCodes.V1Profile);
            }

            if (part.Contains('?') || (part.Contains('*') && (part != "*" || i == 0)))
            {
                return PolicyDecision.Deny(PolicyReasonCodes.V1Wildcard);
            }

            if (L2Rules.DeniedSegmentNames.Contains(part))
            {
                return PolicyDecision.Deny(PolicyReasonCodes.V3DeniedSegment);
            }
        }

        if (L2Rules.IsPersonalDataRoot(rule.Root))
        {
            if (parts.Length < 2)
            {
                return PolicyDecision.Deny(PolicyReasonCodes.V4TooShallow);
            }

            if (!L2Rules.AllowedLeafNames.Contains(parts[^1]))
            {
                return PolicyDecision.Deny(PolicyReasonCodes.V2LeafNotAllowed);
            }
        }

        if (rule.IsMachineScope && (!AllowedRootCatalog.IsMachineScope(rule.Root) || rule.MinAgeHours < MinMachineAgeHours))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.V6MachineScope);
        }

        if (!_roots.Contains(rule.Root))
        {
            return PolicyDecision.Deny(PolicyReasonCodes.L2RootUnavailable);
        }

        // 와일드카드·프로필 자리를 일반 이름으로 바꿔 루트와 합친 경로가 L1에 걸리거나 루트를 벗어나지 않는지 확인한다.
        var concrete = string.Join('\\', parts.Select(p => p is "*" or ProfilePlaceholder ? "x" : p));
        foreach (var rootPath in _roots.GetRoots(rule.Root))
        {
            var combined = PathNormalizer.Normalize(rootPath + "\\" + concrete);
            if (!combined.IsValid)
            {
                return PolicyDecision.Deny(PolicyReasonCodes.InvalidPath);
            }

            if (L1Rules.IsDeniedPath(combined.Path!))
            {
                return PolicyDecision.Deny(PolicyReasonCodes.L1Path);
            }

            if (!PathComparer.IsUnder(rootPath, combined.Path!, includeSelf: false))
            {
                return PolicyDecision.Deny(PolicyReasonCodes.L2OutsideRoot);
            }
        }

        return PolicyDecision.Allowed;
    }
}
