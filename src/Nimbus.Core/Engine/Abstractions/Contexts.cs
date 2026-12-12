// 설계 근거: docs/design/modules.md 1.3절(단계별 컨텍스트).
// 취소 토큰은 각 단계 메서드의 ct 인자로 전달한다(IOptimizationModule). 컨텍스트에는 진행률·시계·정책을 둔다.
namespace Nimbus.Engine.Abstractions;

/// <summary>Scan·ReadState 단계. 읽기 객체만 가진다.</summary>
public class ScanContext
{
    public required HostKind Host { get; init; }
    public required IFileSystemReader Files { get; init; }
    public required IRegistryReader Registry { get; init; }
    public required IServiceReader Services { get; init; }
    public required ITaskSchedulerReader Tasks { get; init; }
    public required ISignatureInspector Signatures { get; init; }
    public required IProcessInspector Processes { get; init; }
    public required IEventLogReader EventLog { get; init; }
    public required IEnvironmentInfo Environment { get; init; }
    public required IDefinitionSet Definitions { get; init; }
    public required IClock Clock { get; init; }
    public required IProgress<ScanProgress> Progress { get; init; }
    public required IModuleLog Log { get; init; }

    /// <summary>시각 효과 시스템 매개변수(F-25). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.ISystemParameters SystemParameters { get; init; } = Nimbus.Core.Platform.UnsupportedSystemParameters.Instance;

    /// <summary>전원 구성표·오버레이(F-24). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.IPowerSettings Power { get; init; } = Nimbus.Core.Platform.UnsupportedPowerSettings.Instance;

    /// <summary>대용량 파일 탐색(F-14). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.ILargeFileSystem LargeFiles { get; init; } = Nimbus.Core.Platform.UnsupportedLargeFileSystem.Instance;
}

/// <summary>Capture·Apply·Verify·Rollback 단계. 읽기 객체에 쓰기 객체가 더해진다.</summary>
public sealed class MutationContext : ScanContext
{
    public required string SessionId { get; init; }

    /// <summary>이 컨텍스트로 처리할 수 있는 범위(호스트가 고정).</summary>
    public required ChangeScope Scope { get; init; }
    public required IFileSystemWriter FileWriter { get; init; }
    public required IRegistryWriter RegistryWriter { get; init; }
    public required IServiceController ServiceController { get; init; }
    public required ITaskSchedulerWriter TaskWriter { get; init; }
    public required IRecoveryFlagStore RecoveryFlags { get; init; }
    public required IArtifactStore Artifacts { get; init; }

    /// <summary>고정 외부 명령 실행기(DISM 등). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public IExternalToolRunner ToolRunner { get; init; } = UnsupportedToolRunner.Instance;

    /// <summary>휴지통 이동(F-14). 영구 삭제 경로는 없다. 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.IRecycleBin RecycleBin { get; init; } = Nimbus.Core.Platform.UnsupportedRecycleBin.Instance;
}

/// <summary>Plan(Preview) 단계. OS 접근 객체가 없다.</summary>
public sealed class PreviewContext
{
    public required PolicyContext Policy { get; init; }
    public required UserSettings Settings { get; init; }
    public required IClock Clock { get; init; }
}

/// <summary>정책 평가에 필요한 입력 묶음(L1~L4 + 관리되는 PC + 에디션).</summary>
public sealed class PolicyContext
{
    public required IPolicyEvaluator Evaluator { get; init; }
    public required ManagedPcState ManagedPc { get; init; }
    public required EditionInfo Edition { get; init; }
}
