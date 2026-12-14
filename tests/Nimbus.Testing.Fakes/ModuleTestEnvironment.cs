using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Testing.Fakes;

/// <summary>모듈 테스트 한 건이 쓰는 페이크 묶음과 단계별 컨텍스트 팩토리.</summary>
public sealed class ModuleTestEnvironment
{
    public FaultInjector Faults { get; } = new();
    public FixedClock Clock { get; } = new();
    public MemoryFileSystem Files { get; }
    public MemoryRegistry Registry { get; }
    public StubServices Services { get; } = new();
    public StubTasks Tasks { get; } = new();
    public FakeToolRunner Tools { get; } = new();
    public FakeSystemParameters SystemParameters { get; } = new();
    public FakeVolumes Volumes { get; } = new();
    public FakePower PowerStatus { get; } = new();
    public FakeDefragRunner Defrag { get; } = new();
    public FakePowerSettings Power { get; } = new();
    public FakeLargeFileSystem LargeFiles { get; } = new();
    public FakeRecycleBin RecycleBin { get; }
    public FakeReadinessProbe Readiness { get; } = new();

    /// <summary>스캔 컨텍스트의 OsBuild 값(예: "19045.0" Windows 10, "26200.0" Windows 11).</summary>
    public string OsBuild { get; set; } = "26200.0";

    public ManagedPcState ManagedPc { get; set; } = new(false);

    /// <summary>서비스·도구·파일 삭제 호출을 한 줄로 모은 순서 기록.</summary>
    public List<string> Events { get; } = [];
    public StubInspectors Inspectors { get; } = new();
    public StubModuleLog Log { get; } = new();
    public MemoryRecoveryFlags RecoveryFlags { get; } = new();
    public MemoryArtifactStore Artifacts { get; } = new();
    public List<ScanProgress> Progress { get; } = [];

    public HostKind Host { get; set; } = HostKind.Ui;
    public ChangeScope Scope { get; set; } = ChangeScope.User;
    public string SessionId { get; set; } = "s-1";

    public ModuleTestEnvironment()
    {
        Files = new MemoryFileSystem(Faults);
        Registry = new MemoryRegistry(Faults);
        Services.EventSink = Events;
        Tools.EventSink = Events;
        Defrag.EventSink = Events;
        Files.EventSink = Events;
        RecycleBin = new FakeRecycleBin(LargeFiles);
    }

    /// <summary>파일·레지스트리 전체 상태. 두 시점의 값이 같으면 원상태다.</summary>
    public IReadOnlyList<string> Snapshot() =>
        [.. Files.Snapshot().Select(s => "fs|" + s), .. Registry.Snapshot().Select(s => "reg|" + s), .. SystemParameters.Snapshot().Select(s => "spi|" + s), .. Power.Snapshot().Select(s => "pwr|" + s), .. Services.Snapshot().Select(s => "svc|" + s)];

    /// <summary>파일·레지스트리에 성공한 쓰기 호출 수.</summary>
    public int WriteCount => Files.WriteLog.Count + Registry.WriteLog.Count + SystemParameters.WriteLog.Count + Power.WriteLog.Count + Services.StartTypeWrites.Count;

    public ScanContext CreateScanContext() => new()
    {
        Host = Host,
        Files = Files,
        Registry = Registry,
        Services = Services,
        Tasks = Tasks,
        Signatures = Inspectors,
        Processes = Inspectors,
        EventLog = Inspectors,
        Environment = new StubEnvironment(OsBuild),
        Definitions = new StubDefinitions(),
        Clock = Clock,
        Progress = new SyncProgress<ScanProgress>(Progress.Add),
        Log = Log,
        SystemParameters = SystemParameters,
        Volumes = Volumes,
        PowerStatus = PowerStatus,
        Power = Power,
        LargeFiles = LargeFiles,
        Readiness = Readiness,
        ManagedPc = ManagedPc,
    };

    public MutationContext CreateMutationContext() => new()
    {
        Host = Host,
        Files = Files,
        Registry = Registry,
        Services = Services,
        Tasks = Tasks,
        Signatures = Inspectors,
        Processes = Inspectors,
        EventLog = Inspectors,
        Environment = new StubEnvironment(OsBuild),
        Definitions = new StubDefinitions(),
        Clock = Clock,
        Progress = new SyncProgress<ScanProgress>(Progress.Add),
        Log = Log,
        SystemParameters = SystemParameters,
        Volumes = Volumes,
        PowerStatus = PowerStatus,
        Power = Power,
        Readiness = Readiness,
        ManagedPc = ManagedPc,
        SessionId = SessionId,
        Scope = Scope,
        FileWriter = Files,
        RegistryWriter = Registry,
        ServiceController = Services,
        TaskWriter = Tasks,
        RecoveryFlags = RecoveryFlags,
        Artifacts = Artifacts,
        ToolRunner = Tools,
        LargeFiles = LargeFiles,
        RecycleBin = RecycleBin,
        DefragRunner = Defrag,
    };

    public PreviewContext CreatePreviewContext() => new()
    {
        Policy = new PolicyContext
        {
            Evaluator = new StubPolicy(),
            ManagedPc = ManagedPc,
            Edition = new EditionInfo("Pro", false, false),
        },
        Settings = new UserSettings([], 7),
        Clock = Clock,
    };

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
