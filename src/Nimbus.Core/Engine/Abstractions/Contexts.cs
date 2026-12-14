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

    /// <summary>볼륨 조회(F-23). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public IVolumeInspector Volumes { get; init; } = UnsupportedVolumeInspector.Instance;

    /// <summary>전원 상태(F-23 배터리 경고). 연결하지 않으면 알 수 없음.</summary>
    public IPowerStatus PowerStatus { get; init; } = UnknownPowerStatus.Instance;

    /// <summary>전원 구성표·오버레이(F-24). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.IPowerSettings Power { get; init; } = Nimbus.Core.Platform.UnsupportedPowerSettings.Instance;

    /// <summary>대용량 파일 탐색(F-14). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.ILargeFileSystem LargeFiles { get; init; } = Nimbus.Core.Platform.UnsupportedLargeFileSystem.Instance;

    /// <summary>Windows 11 요건·백신 조회(F-17). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public Nimbus.Core.Platform.ISystemReadinessProbe Readiness { get; init; } = Nimbus.Core.Platform.UnsupportedReadinessProbe.Instance;

    /// <summary>관리되는 PC 판정(F-22). 스캔 단계에서 C8 항목을 만들지 않을 때 쓴다. 호스트가 연결하지 않으면 비관리로 본다.</summary>
    public ManagedPcState ManagedPc { get; init; } = new(false);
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

    /// <summary>defrag.exe 실행기(F-23). 연결하지 않으면 호출 때 예외를 던진다.</summary>
    public IDefragRunner DefragRunner { get; init; } = UnsupportedDefragRunner.Instance;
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
