// 설계 근거: modules.md 3.7절(F-22), architecture.md P-6. 모듈이 아니라 PolicyContext를 만드는 엔진 서비스다.
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Engine.Safety;

/// <summary>환경 감지 결과. 엔진이 <see cref="PolicyContext"/>에 주입한다.</summary>
public sealed record EnvironmentSnapshot(ManagedPcState ManagedPc, EditionInfo Edition, int BuildNumber);

/// <summary>
/// 관리되는 PC·에디션을 판정한다. 신호 조회가 하나라도 예외를 던지면 관리되는 PC로 간주한다(P-6).
/// 앱 시작 시 한 번 만들어 세션 동안 캐시한다.
/// </summary>
public sealed class EnvironmentDetector(IManagementProbe probe, Core.Platform.IEnvironmentInfo environment)
{
    private static readonly EditionInfo UnknownEdition = new("Unknown", false, false);

    public EnvironmentSnapshot Detect()
    {
        ManagedReason reason = ManagedReason.None;
        bool failed = false;

        Check(probe.IsDomainJoined, ManagedReason.Domain);
        Check(probe.IsEntraJoined, ManagedReason.EntraJoined);
        Check(probe.HasMdmEnrollment, ManagedReason.MdmEnrolled);
        Check(probe.HasGroupPolicyHistory, ManagedReason.GroupPolicy);

        EditionInfo edition = UnknownEdition;
        int build = 0;
        try
        {
            OsInfo os = environment.GetOsInfo();
            edition = ClassifyEdition(os.EditionId);
            build = os.BuildNumber;
        }
        catch (Exception)
        {
            failed = true; // 에디션을 못 읽어도 보수적으로 관리되는 PC 취급(P-6).
        }

        if (failed)
            reason |= ManagedReason.DetectionFailed;

        return new EnvironmentSnapshot(new ManagedPcState(reason != ManagedReason.None, reason), edition, build);

        void Check(Func<bool> signal, ManagedReason onTrue)
        {
            try
            {
                if (signal())
                    reason |= onTrue;
            }
            catch (Exception)
            {
                failed = true;
            }
        }
    }

    /// <summary>EditionID(예: Core, Professional, EnterpriseS, Education)를 분류한다. 모르는 값은 Home·기업 둘 다 아니다.</summary>
    public static EditionInfo ClassifyEdition(string? editionId)
    {
        if (string.IsNullOrWhiteSpace(editionId))
            return UnknownEdition;

        string id = editionId.Trim();
        bool home = id.StartsWith("Core", StringComparison.OrdinalIgnoreCase);
        bool enterpriseOrEducation =
            id.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) ||
            id.Contains("Education", StringComparison.OrdinalIgnoreCase);
        return new EditionInfo(id, home, enterpriseOrEducation);
    }
}
