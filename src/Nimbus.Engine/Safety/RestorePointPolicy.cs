// 설계 근거: architecture.md 6.1절(F-21 정책), feature-spec.md 2.10 예외 표.
using Nimbus.Core.Platform;
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Safety;

public enum RestorePointOutcomeKind
{
    /// <summary>복원 지점을 만들었다. 배치 뒤 End를 호출한다.</summary>
    Created,

    /// <summary>복원 지점이 필요 없어 시도하지 않았다.</summary>
    NotRequired,

    /// <summary>만들 수 없어 사용자 확인이 필요하다. <see cref="RestorePointOutcome.Choices"/> 중에서 고른다.</summary>
    NeedsUserConfirmation,

    /// <summary>필수인데 만들 수 없어 진행하지 않는다(계속 선택지 없음).</summary>
    Blocked,
}

public enum RestorePointSkipReason { None, SystemProtectionDisabled, FrequencyLimited, Failed }

public enum RestorePointChoice { EnableSystemProtection, ContinueWithoutRestorePoint, UseRecentRestorePoint, Cancel }

public sealed record RestorePointOutcome(
    RestorePointOutcomeKind Kind,
    RestorePointSkipReason SkipReason,
    IReadOnlyList<RestorePointChoice> Choices,
    long SequenceNumber = 0)
{
    public bool CanProceedWithoutPrompt => Kind is RestorePointOutcomeKind.Created or RestorePointOutcomeKind.NotRequired;
}

/// <summary>복원 지점 시도와 실패 시 결과 판정. 호출 시점은 시스템 범위 변경 직전(C7)이다.</summary>
public sealed class RestorePointPolicy(IRestorePointApi api)
{
    private static readonly IReadOnlyList<RestorePointChoice> NoChoices = [];

    /// <summary>
    /// 세션 요구 수준 결정: 서비스 변경이 있으면 필수, 시스템 범위 설정 변경이 있으면 시도,
    /// 그 밖(사용자 범위·삭제형 정리)은 불필요.
    /// </summary>
    public static RestorePointRequirement Classify(bool hasMachineSettingChange, bool hasServiceStartTypeChange)
        => hasServiceStartTypeChange ? RestorePointRequirement.Mandatory
            : hasMachineSettingChange ? RestorePointRequirement.Attempt
            : RestorePointRequirement.None;

    public RestorePointOutcome Attempt(RestorePointRequirement requirement, string description)
    {
        if (requirement == RestorePointRequirement.None)
            return Resolve(requirement, new RestorePointApiResult(RestorePointApiStatus.Failed, 0, 0));

        RestorePointApiResult result;
        try
        {
            result = api.Begin(description);
        }
        catch (Exception)
        {
            result = new RestorePointApiResult(RestorePointApiStatus.Failed, 0, 0);
        }

        return Resolve(requirement, result);
    }

    /// <summary>API 응답을 정책 결과로 바꾼다(테스트에서 직접 호출할 수 있다).</summary>
    public static RestorePointOutcome Resolve(RestorePointRequirement requirement, RestorePointApiResult result)
    {
        if (requirement == RestorePointRequirement.None)
            return new RestorePointOutcome(RestorePointOutcomeKind.NotRequired, RestorePointSkipReason.None, NoChoices);

        bool mandatory = requirement == RestorePointRequirement.Mandatory;
        return result.Status switch
        {
            RestorePointApiStatus.Created =>
                new RestorePointOutcome(RestorePointOutcomeKind.Created, RestorePointSkipReason.None, NoChoices, result.SequenceNumber),

            // 시스템 보호 꺼짐: 시도형은 [켜기][없이 계속][취소], 필수형은 진행하지 않는다.
            RestorePointApiStatus.SystemProtectionDisabled => mandatory
                ? new RestorePointOutcome(RestorePointOutcomeKind.Blocked, RestorePointSkipReason.SystemProtectionDisabled, NoChoices)
                : Confirm(RestorePointSkipReason.SystemProtectionDisabled,
                    RestorePointChoice.EnableSystemProtection, RestorePointChoice.ContinueWithoutRestorePoint, RestorePointChoice.Cancel),

            // 24시간 빈도 제한: 최근 복원 지점 사용 여부를 묻는다. 필수형에는 '없이 계속'이 없다.
            RestorePointApiStatus.FrequencyLimited => mandatory
                ? Confirm(RestorePointSkipReason.FrequencyLimited, RestorePointChoice.UseRecentRestorePoint, RestorePointChoice.Cancel)
                : Confirm(RestorePointSkipReason.FrequencyLimited,
                    RestorePointChoice.UseRecentRestorePoint, RestorePointChoice.ContinueWithoutRestorePoint, RestorePointChoice.Cancel),

            _ => mandatory
                ? new RestorePointOutcome(RestorePointOutcomeKind.Blocked, RestorePointSkipReason.Failed, NoChoices)
                : Confirm(RestorePointSkipReason.Failed, RestorePointChoice.ContinueWithoutRestorePoint, RestorePointChoice.Cancel),
        };
    }

    /// <summary>배치가 끝나면 호출한다. 생성된 복원 지점이 있을 때만 의미가 있다.</summary>
    public void End(RestorePointOutcome outcome)
    {
        if (outcome.Kind != RestorePointOutcomeKind.Created)
            return;
        try
        {
            api.End(outcome.SequenceNumber);
        }
        catch (Exception)
        {
            // 종료 실패는 변경을 되돌릴 사유가 아니다. 미완료 지점은 Windows가 정리한다(6.1).
        }
    }

    private static RestorePointOutcome Confirm(RestorePointSkipReason reason, params RestorePointChoice[] choices)
        => new(RestorePointOutcomeKind.NeedsUserConfirmation, reason, choices);
}
