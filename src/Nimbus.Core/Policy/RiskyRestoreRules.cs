using Nimbus.Core.History;

namespace Nimbus.Core.Policy;

/// <summary>
/// F-17 위험 설정 원상 복구의 허용 방향(modules.md 3.7.6절). <c>wuauserv</c>와 Defender 정책 값은 L1이 통째로 거부하는 대상이지만,
/// '켜는 방향'(서비스 → 수동, 정책 값 삭제)으로만 바꾸는 요청은 이 규칙이 허용한다. 반대 방향(서비스 → 사용 안 함, 정책 값 = 1)은 거부한다.
/// 순수 함수이며 대소문자를 무시한다.
/// </summary>
public static class RiskyRestoreRules
{
    public const string UpdateService = "wuauserv";
    public const string DefenderPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows Defender";
    public const string RealTimeProtectionKey = DefenderPolicyKey + @"\Real-Time Protection";
    public const string DisableAntiSpywareValue = "DisableAntiSpyware";
    public const string DisableRealtimeMonitoringValue = "DisableRealtimeMonitoring";

    /// <summary>서비스를 되돌릴 시작 유형(SERVICE_DEMAND_START). 이 값만 허용한다.</summary>
    public const string RestoredStartType = "Manual";

    public const string ReasonRiskyDirection = "L1.RiskyDirection";

    public static bool IsRestoreTarget(TargetRef target) => target.Type switch
    {
        TargetType.Service => string.Equals(target.ServiceName, UpdateService, StringComparison.OrdinalIgnoreCase),
        TargetType.RegistryValue => string.Equals(target.Hive, "HKLM", StringComparison.OrdinalIgnoreCase)
            && ((Eq(target.Key, DefenderPolicyKey) && Eq(target.ValueName, DisableAntiSpywareValue))
                || (Eq(target.Key, RealTimeProtectionKey) && Eq(target.ValueName, DisableRealtimeMonitoringValue))),
        _ => false,
    };

    /// <summary>
    /// 복구 대상과 바꿀 상태가 허용 방향인지 평가한다. 복구 대상이 아니면 L1 서비스·레지스트리 거부를 그대로 적용하는 쪽이 판단하므로
    /// 여기서는 거부(<see cref="ReasonRiskyDirection"/>)로 돌려준다.
    /// </summary>
    public static PolicyDecision Evaluate(TargetRef target, TargetState? desired)
    {
        if (!IsRestoreTarget(target) || desired is null)
            return PolicyDecision.Deny(ReasonRiskyDirection);

        return target.Type == TargetType.Service
            ? Eq(desired.StartType, RestoredStartType) ? PolicyDecision.Allowed : PolicyDecision.Deny(ReasonRiskyDirection)
            : desired.Exists == false ? PolicyDecision.Allowed : PolicyDecision.Deny(ReasonRiskyDirection);
    }

    /// <summary>IPC 요청의 바꿀 값 문자열(<c>desired</c> 인수)이 허용 방향인지. 서비스는 "Manual", 정책 값은 "Deleted"만 허용한다.</summary>
    public static PolicyDecision EvaluateRequested(TargetRef target, string? desired)
    {
        if (!IsRestoreTarget(target))
            return PolicyDecision.Deny(ReasonRiskyDirection);
        if (desired is null)
            return PolicyDecision.Allowed;

        var allowed = target.Type == TargetType.Service ? RestoredStartType : "Deleted";
        return Eq(desired, allowed) ? PolicyDecision.Allowed : PolicyDecision.Deny(ReasonRiskyDirection);
    }

    private static bool Eq(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
