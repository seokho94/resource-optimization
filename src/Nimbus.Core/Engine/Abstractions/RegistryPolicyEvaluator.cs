// 설계 근거: architecture.md 6.2절(L1 거부 → L2 허용 목록). 호스트가 PolicyContext에 넣는 기본 평가기.
using Nimbus.Core.Paths;
using Nimbus.Core.Policy;
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Abstractions;

/// <summary>
/// 레지스트리 값·서비스·예약 작업 대상을 Nimbus.Core의 L1·L2 규칙으로 평가한다. 지원하지 않는 대상 유형은 거부한다.
/// 순수 함수이며 파일 경로 대상은 허용 루트 정보가 필요하므로 이 평가기에서 다루지 않는다.
/// </summary>
public sealed class RegistryPolicyEvaluator : IPolicyEvaluator
{
    private static readonly PolicyEvaluator Core = new(AllowedRootSet.Empty);

    public PolicyVerdict Evaluate(TargetRef target, ChangeScope scope, RiskLevel risk)
    {
        Nimbus.Core.Policy.PolicyDecision decision = target.Type switch
        {
            TargetType.RegistryValue or TargetType.RegistryKey when target.Hive is not null && target.Key is not null =>
                Core.EvaluateRegistryKey(target.Hive + "\\" + target.Key),
            TargetType.Service when target.ServiceName is not null => PolicyEvaluator.EvaluateService(target.ServiceName),
            TargetType.ScheduledTask when target.TaskPath is not null =>
                L1Rules.IsScheduledDefragTask(target.TaskPath) && scope == ChangeScope.Machine
                    ? Nimbus.Core.Policy.PolicyDecision.Allowed // F-23: 켜기만 허용되는 유일한 \Microsoft\ 작업. 끄기는 요청 단계에서 거부한다.
                    : PolicyEvaluator.EvaluateScheduledTask(target.TaskPath),
            // F-23 볼륨 최적화(defrag /O /U 고정).
            TargetType.SystemParameter when scope == ChangeScope.Machine && target.Key == "DiskOptimize" => Nimbus.Core.Policy.PolicyDecision.Allowed,
            // 정리 모듈의 고정 대상. 파일 집합은 컴파일된 허용 루트 이름이면서 범위가 맞아야 하고(L2), 명령형 대상은 F-03 고정 이름만 통과한다.
            TargetType.FileSet when Enum.TryParse<AllowedRootId>(target.Key, false, out var root)
                && AllowedRootCatalog.IsMachineScope(root) == (scope == ChangeScope.Machine) => Nimbus.Core.Policy.PolicyDecision.Allowed,
            TargetType.SystemParameter when scope == ChangeScope.Machine && target.Key is "DeliveryOptimization" or "ComponentStore" =>
                Nimbus.Core.Policy.PolicyDecision.Allowed,
            // F-25 시각 효과(사용자 범위 SPI 값). 글꼴 다듬기는 모듈이 만들지 않는다.
            TargetType.SystemParameter when scope == ChangeScope.User && target.Key == "VisualEffects" =>
                Nimbus.Core.Policy.PolicyDecision.Allowed,
            // F-24 전원 구성표·오버레이(사용자 범위). 구성표 생성·값 쓰기 대상은 만들지 않는다.
            TargetType.PowerScheme when scope == ChangeScope.User && target.Key is "Scheme" or "Overlay" =>
                Nimbus.Core.Policy.PolicyDecision.Allowed,
            _ => Nimbus.Core.Policy.PolicyDecision.Deny("Policy.UnsupportedTarget"),
        };

        return decision.IsDenied
            ? new PolicyVerdict(Model.PolicyDecision.Denied, decision.ReasonCode)
            : new PolicyVerdict(Model.PolicyDecision.Allowed, null);
    }
}
