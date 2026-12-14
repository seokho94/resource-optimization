using System.Security.Principal;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Platform.Windows.Registry;

namespace Nimbus.Platform.Windows.Hosting;

/// <summary>
/// 호스트(UI·상승 작업자·개발 도구)가 모듈에 넘기는 컨텍스트 조립. 레지스트리는 실제 구현을 쓰고
/// 아직 만들지 않은 플랫폼 객체는 호출 시 예외를 던지는 자리표시자로 채운다(M1에서 모듈과 함께 교체).
/// </summary>
public static class ModuleHostContexts
{
    public static MutationContext CreateMutation(HostKind host, ChangeScope scope, string sessionId, IRegistry registry,
        IClock? clock = null, IModuleLog? log = null, ManagedPcState? managedPc = null,
        Nimbus.Platform.Windows.Files.EngineFileSystem? files = null)
    {
        var reg = new EngineRegistryAdapter(registry);
        var realFiles = files;
        IFileSystemReader readerFs = realFiles ?? (IFileSystemReader)new UnsupportedFileSystem();
        IFileSystemWriter writerFs = realFiles ?? (IFileSystemWriter)new UnsupportedFileSystem();
        var services = new Nimbus.Platform.Windows.Services.WindowsServiceManager();
        var tasks = new Nimbus.Platform.Windows.Tasks.WindowsTaskScheduler();
        var inspectors = new UnsupportedInspectors();
        var artifacts = new UnsupportedRecoveryAndArtifacts();
        return new MutationContext
        {
            Host = host,
            Files = readerFs,
            Registry = reg,
            Services = services,
            Tasks = tasks,
            Signatures = inspectors,
            Processes = inspectors,
            EventLog = inspectors,
            Environment = new EngineEnvironment(),
            Definitions = new EmptyDefinitions(),
            Clock = clock ?? SystemClock.Instance,
            Progress = new Progress<ScanProgress>(),
            Log = log ?? new NullModuleLog(),
            SessionId = sessionId,
            Scope = scope,
            FileWriter = writerFs,
            RegistryWriter = reg,
            ServiceController = services,
            TaskWriter = tasks,
            RecoveryFlags = artifacts,
            Artifacts = artifacts,
            ToolRunner = new Nimbus.Platform.Windows.Info.WindowsExternalToolRunner(),
            SystemParameters = new Nimbus.Platform.Windows.Info.WindowsSystemParameters(),
            Volumes = new Nimbus.Platform.Windows.Info.WindowsVolumeInspector(),
            PowerStatus = new Nimbus.Platform.Windows.Info.WindowsPowerStatus(),
            DefragRunner = new Nimbus.Platform.Windows.Info.WindowsDefragRunner(),
            Power = new Nimbus.Platform.Windows.Info.WindowsPowerSettings(),
            LargeFiles = new Nimbus.Platform.Windows.Files.WindowsLargeFileSystem(),
            RecycleBin = new Nimbus.Platform.Windows.Files.WindowsRecycleBin(),

            Readiness = new Nimbus.Platform.Windows.Info.WindowsReadinessProbe(),
            ManagedPc = managedPc ?? new ManagedPcState(false),
        };
    }

    /// <summary>Scan·ReadState 단계용(읽기 객체만). 객체 구성은 <see cref="CreateMutation"/>과 같다.</summary>
    public static ScanContext CreateScan(HostKind host, IRegistry registry, IClock? clock = null, IModuleLog? log = null,
        Nimbus.Platform.Windows.Files.EngineFileSystem? files = null)
    {
        var inspectors = new UnsupportedInspectors();
        return new ScanContext
        {
            Host = host,
            Files = files ?? (IFileSystemReader)new UnsupportedFileSystem(),
            Registry = new EngineRegistryAdapter(registry),
            Services = new UnsupportedServices(),
            Tasks = new Nimbus.Platform.Windows.Tasks.WindowsTaskScheduler(),
            Signatures = inspectors,
            Processes = inspectors,
            EventLog = inspectors,
            Environment = new EngineEnvironment(),
            Definitions = new EmptyDefinitions(),
            Clock = clock ?? SystemClock.Instance,
            Progress = new Progress<ScanProgress>(),
            Log = log ?? new NullModuleLog(),
        };
    }

    /// <summary>Plan 단계용. 관리되는 PC 판정이 없으면 비관리로 둔다(호출하는 호스트가 <see cref="ManagedPcState"/>를 넘기는 것이 원칙).</summary>
    public static PreviewContext CreatePreview(IClock? clock = null) =>
        CreatePreview(new ManagedPcState(false), new EditionInfo("Unknown", false, false), clock);

    /// <summary>Plan 단계용. 환경 감지(EnvironmentDetector) 결과를 정책 컨텍스트에 넣는다.</summary>
    public static PreviewContext CreatePreview(ManagedPcState managedPc, EditionInfo edition, IClock? clock = null) => new()
    {
        Policy = new PolicyContext
        {
            Evaluator = new RegistryPolicyEvaluator(),
            ManagedPc = managedPc,
            Edition = edition,
        },
        Settings = new UserSettings([], 7),
        Clock = clock ?? SystemClock.Instance,
    };

    private sealed class EngineEnvironment : Nimbus.Engine.Abstractions.IEnvironmentInfo
    {
        public string OsBuild { get; } = Environment.OSVersion.Version.ToString();
        public EditionInfo Edition { get; } = new("Unknown", false, false);
        public string Architecture { get; } = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();
        public string UserSid { get; } = WindowsIdentity.GetCurrent().User?.Value ?? "";
    }
}
