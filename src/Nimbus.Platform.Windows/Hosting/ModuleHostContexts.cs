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
        IClock? clock = null, IModuleLog? log = null)
    {
        var reg = new EngineRegistryAdapter(registry);
        var fs = new UnsupportedFileSystem();
        var services = new UnsupportedServices();
        var tasks = new Nimbus.Platform.Windows.Tasks.WindowsTaskScheduler();
        var inspectors = new UnsupportedInspectors();
        var artifacts = new UnsupportedRecoveryAndArtifacts();
        return new MutationContext
        {
            Host = host,
            Files = fs,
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
            FileWriter = fs,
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
        };
    }

    /// <summary>Plan 단계용. 관리되는 PC 판정은 M1에서 구현하며 지금은 항상 비관리로 둔다.</summary>
    public static PreviewContext CreatePreview(IClock? clock = null) => new()
    {
        Policy = new PolicyContext
        {
            Evaluator = new RegistryPolicyEvaluator(),
            ManagedPc = new ManagedPcState(false),
            Edition = new EditionInfo("Unknown", false, false),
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
