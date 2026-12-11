using Nimbus.Engine.Safety;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Platform.Windows.Safety;

namespace Nimbus.DevCli;

/// <summary>
/// F-21·F-22 실기 확인 도구.
/// <list type="bullet">
/// <item><c>env detect</c>: 현재 PC의 관리되는 PC·에디션 감지 결과를 신호별로 출력한다(읽기 전용).</item>
/// <item><c>restore-point check</c>: 복원 지점을 실제로 만들고 정책 결과를 출력한다(관리자 권한 터미널, 시스템 보호 켜짐 기준).</item>
/// </list>
/// </summary>
internal static class SafetyCommands
{
    public static int Run(string[] args)
    {
        if (args.Length >= 2 && args[0] == "env" && args[1] == "detect")
            return DetectEnvironment();
        if (args.Length >= 2 && args[0] == "restore-point" && args[1] == "check")
            return CheckRestorePoint();
        return Usage();
    }

    public static bool Handles(string[] args) => args.Length > 0 && args[0] is "env" or "restore-point";

    private static int DetectEnvironment()
    {
        var probe = new WindowsManagementProbe();
        Console.WriteLine("[신호별 조회]");
        Signal("도메인 가입 (NetGetJoinInformation)", probe.IsDomainJoined);
        Signal("Entra ID 가입 (NetGetAadJoinInformation)", probe.IsEntraJoined);
        Signal("MDM 등록 (Enrollments)", probe.HasMdmEnrollment);
        Signal("그룹 정책 이력 (Group Policy\\History)", probe.HasGroupPolicyHistory);

        var detector = new EnvironmentDetector(probe, new WindowsEnvironmentInfo(new WindowsRegistry()));
        EnvironmentSnapshot snapshot = detector.Detect();
        Console.WriteLine();
        Console.WriteLine("[판정 결과 = PolicyContext에 주입되는 값]");
        Console.WriteLine($"관리되는 PC : {(snapshot.ManagedPc.IsManaged ? "예" : "아니요")}");
        Console.WriteLine($"근거        : {snapshot.ManagedPc.Reason}");
        Console.WriteLine($"에디션      : {snapshot.Edition.Name} (Home={snapshot.Edition.IsHome}, 기업·교육={snapshot.Edition.IsEnterpriseOrEducation})");
        Console.WriteLine($"빌드        : {snapshot.BuildNumber}");
        return 0;

        static void Signal(string label, Func<bool> read)
        {
            try
            {
                Console.WriteLine($"  {label}: {(read() ? "예" : "아니요")}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  {label}: 조회 실패 ({ex.GetType().Name}: {ex.Message}) → 관리되는 PC로 간주");
            }
        }
    }

    private static int CheckRestorePoint()
    {
        var policy = new RestorePointPolicy(new WindowsRestorePointApi());
        RestorePointOutcome outcome = policy.Attempt(Nimbus.Engine.Model.RestorePointRequirement.Attempt, "Nimbus DevCli 확인");
        Console.WriteLine($"결과        : {outcome.Kind}");
        Console.WriteLine($"건너뜀 사유 : {outcome.SkipReason}");
        Console.WriteLine($"선택지      : {(outcome.Choices.Count == 0 ? "(없음)" : string.Join(", ", outcome.Choices))}");
        Console.WriteLine($"순번        : {outcome.SequenceNumber}");
        policy.End(outcome);
        return outcome.Kind is RestorePointOutcomeKind.Created or RestorePointOutcomeKind.NeedsUserConfirmation ? 0 : 1;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("""
            사용법:
              Nimbus.DevCli env detect                 (현재 PC의 관리되는 PC·에디션 감지 결과)
              Nimbus.DevCli restore-point check        (관리자 권한 터미널: 복원 지점 생성 시도와 정책 결과)
            """);
        return 2;
    }
}
