namespace Nimbus.Core.Platform;

/// <summary>
/// 관리되는 PC 신호 조회(F-22). OS 의존 구현은 Nimbus.Platform.Windows에 있고, 판정은 Engine의 <c>EnvironmentDetector</c>가 한다.
/// 각 메서드는 조회에 실패하면 예외를 던진다 — 호출자가 P-6(실패 시 관리되는 PC로 간주)을 적용한다.
/// </summary>
public interface IManagementProbe
{
    /// <summary>Active Directory 도메인 가입 여부(<c>NetGetJoinInformation</c>).</summary>
    bool IsDomainJoined();

    /// <summary>Microsoft Entra ID 가입·하이브리드 가입 여부(<c>NetGetAadJoinInformation</c>).</summary>
    bool IsEntraJoined();

    /// <summary>MDM(Intune 등) 등록 여부(<c>HKLM\SOFTWARE\Microsoft\Enrollments\*</c>).</summary>
    bool HasMdmEnrollment();

    /// <summary>도메인 그룹 정책이 적용된 흔적(그룹 정책 이력 키) 여부.</summary>
    bool HasGroupPolicyHistory();
}
