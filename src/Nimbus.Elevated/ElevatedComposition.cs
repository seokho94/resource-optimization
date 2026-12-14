using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Platform.Windows.Hosting;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Safety;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;

namespace Nimbus.Elevated;

/// <summary>작업자의 실제 구성 요소 조립. 테스트는 컨텍스트와 이력 저장소를 바꿔 같은 경로를 실행한다.</summary>
public static class ElevatedComposition
{
    /// <summary>이 호스트가 실행할 수 있는 모듈 레지스트리. 새 모듈 어셈블리가 생기면 카탈로그를 여기에 더한다(AD-2).</summary>
    public static ModuleRegistry CreateModuleRegistry() =>
        ModuleRegistry.Create(HostKind.Elevated,
            Nimbus.Engine.Generated.Nimbus_Modules_StartupModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_CleanupModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_PerformanceModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_HealthModuleCatalog.Registrations);

    /// <summary>시스템 범위(Machine) 변경·롤백 실행기. 실제 레지스트리를 쓴다. 관리되는 PC 판정은 작업자 시작 후 처음 필요할 때 한 번 계산해 캐시한다(P-6).</summary>
    public static SessionRunnerBatchExecutor CreateExecutor(IRegistry registry, HistoryStore machineStore, string appVersion = "0.0.0")
    {
        var managed = new Lazy<ManagedPcState>(() =>
            new Nimbus.Engine.Safety.EnvironmentDetector(new WindowsManagementProbe(), new WindowsEnvironmentInfo(registry)).Detect().ManagedPc);
        return CreateExecutor(
            sessionId => ModuleHostContexts.CreateMutation(HostKind.Elevated, ChangeScope.Machine, sessionId, registry, managedPc: managed.Value),
            ModuleHostContexts.CreatePreview(),
            machineStore,
            appVersion);
    }

    /// <summary>중단 세션 복구 서비스(ProcessRecoveryFlags). 같은 시스템 범위 이력 저장소를 쓴다.</summary>
    public static HistoryRecoveryService CreateRecoveryService(IRegistry registry, HistoryStore machineStore) =>
        new(machineStore, sessionId => ModuleHostContexts.CreateMutation(HostKind.Elevated, ChangeScope.Machine, sessionId, registry));

    public static SessionRunnerBatchExecutor CreateExecutor(
        Func<string, MutationContext> contextFactory, PreviewContext preview, HistoryStore machineStore, string appVersion = "0.0.0")
    {
        var sessions = new ModuleSessionService(machineStore, SessionScope.Machine, contextFactory, appVersion);
        return new SessionRunnerBatchExecutor(new ScanBasedChangeResolver(preview), sessions, contextFactory);
    }
}
