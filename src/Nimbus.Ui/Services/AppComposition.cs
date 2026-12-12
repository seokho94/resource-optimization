using System.IO;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Engine.Safety;
using Nimbus.Modules.Cleanup;
using Nimbus.Modules.Privacy;
using Nimbus.Platform.Windows.Hosting;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Platform.Windows.Safety;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.Services;

/// <summary>화면이 쓰는 오케스트레이터·되돌리기 통로와 정의 파일 적용 결과.</summary>
public sealed record AppServices(
    ModuleRegistry Registry,
    IModuleOrchestrator Orchestrator,
    IModuleRollbackService Rollback,
    DefinitionBootstrapResult Definitions);

/// <summary>구성에 필요한 플랫폼 의존. 테스트는 페이크로 바꿔 같은 조립 경로를 실행한다.</summary>
public sealed record AppCompositionInputs(
    Func<ScanContext> ScanContext,
    Func<string, MutationContext> MutationContext,
    PreviewContext Preview,
    HistoryStore UserStore,
    IElevatedBatchChannel Channel,
    IClock Clock,
    DefinitionBootstrapResult Definitions);

/// <summary>정의 파일 적용 결과. 실패한 항목은 내장 기본값을 쓴다.</summary>
public sealed record DefinitionBootstrapResult(
    DefinitionSource CleanupRulesSource,
    bool PrivacyMapFromFile,
    IReadOnlyList<DefinitionRejectionRecord> Rejections);

/// <summary>UI 프로세스의 실제 앱 구성(HistoryComposition과 같은 방식). 모듈 레지스트리·오케스트레이터·되돌리기 통로를 조립한다.</summary>
public static class AppComposition
{
    /// <summary>UI 호스트용 레지스트리. 새 모듈 어셈블리가 생기면 카탈로그를 여기에 더한다(AD-2).</summary>
    public static ModuleRegistry CreateRegistry() =>
        ModuleRegistry.Create(HostKind.Ui,
            Nimbus.Engine.Generated.Nimbus_Modules_StartupModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_CleanupModuleCatalog.Registrations,
            Nimbus.Engine.Generated.Nimbus_Modules_PrivacyModuleCatalog.Registrations);

    /// <summary>실제 플랫폼 객체로 구성한다. 관리되는 PC 판정(P-6)을 미리보기 컨텍스트에 넣고 정의 파일을 검증해 적용한다.</summary>
    public static AppServices CreateDefault(IElevatedBatchChannel channel, Version appVersion)
    {
        var windowsRegistry = new WindowsRegistry();
        var clock = SystemClock.Instance;
        EnvironmentSnapshot env = new EnvironmentDetector(new WindowsManagementProbe(), new WindowsEnvironmentInfo(windowsRegistry)).Detect();
        DefinitionBootstrapResult definitions = DefinitionBootstrap.Apply(
            DefinitionKeyRing.Production, DefinitionBootstrap.DefaultDirectory(), appVersion);

        return Create(new AppCompositionInputs(
            () => ModuleHostContexts.CreateScan(HostKind.Ui, windowsRegistry, clock),
            sessionId => ModuleHostContexts.CreateMutation(HostKind.Ui, ChangeScope.User, sessionId, windowsRegistry, clock),
            ModuleHostContexts.CreatePreview(env.ManagedPc, env.Edition, clock),
            HistoryStore.CreateUserScope(),
            channel,
            clock,
            definitions));
    }

    public static AppServices Create(AppCompositionInputs inputs)
    {
        ModuleRegistry registry = CreateRegistry();
        var sessions = new ModuleSessionService(inputs.UserStore, SessionScope.User, inputs.MutationContext);
        var orchestrator = new ModuleOrchestrator(
            registry, inputs.ScanContext, inputs.Preview, sessions, inputs.Channel, inputs.Clock);
        return new AppServices(registry, orchestrator, new ModuleRollbackService(registry, sessions), inputs.Definitions);
    }
}

/// <summary>
/// 정의 파일(cleanup-rules·registry-map)을 서명 검증한 뒤 모듈 카탈로그에 넣는다(architecture 7.3·7.4).
/// 파일이 없거나 검증에 실패하면 카탈로그는 내장 기본값 그대로다.
/// </summary>
public static class DefinitionBootstrap
{
    public static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), NimbusPaths.ProductFolder, "definitions");

    public static DefinitionBootstrapResult Apply(DefinitionKeyRing keys, string directory, Version appVersion, IHighWaterStore? highWater = null)
    {
        highWater ??= new FileHighWaterStore(Path.Combine(directory, "highwater.json"));
        var rejections = new List<DefinitionRejectionRecord>();

        var loader = new DefinitionLoader(keys, highWater, appVersion);
        DefinitionLoadResult cleanup = loader.Load(
            [new DefinitionCandidate("cleanup-rules", Path.Combine(directory, "cleanup-rules.json"), Path.Combine(directory, "cleanup-rules.json.sig"))]);
        rejections.AddRange(cleanup.Rejections);
        DefinitionSource cleanupSource = DefinitionSource.Builtin;
        if (cleanup.Source == DefinitionSource.Candidate && CleanupRuleCatalog.Use(cleanup.Rules).Count == 0)
            cleanupSource = DefinitionSource.Candidate;

        bool privacyFromFile = false;
        string mapPath = Path.Combine(directory, "registry-map.json");
        try
        {
            if (File.Exists(mapPath))
            {
                VerifySignature(keys, mapPath, mapPath + ".sig");
                RegistryMapFile map = RegistryMapLoader.Load(mapPath, appVersion);
                privacyFromFile = PrivacyMapCatalog.Use(map).Count == 0;
            }
        }
        catch (DefinitionRejectedException ex)
        {
            rejections.Add(new DefinitionRejectionRecord("registry-map", ex.Reason, ex.Message));
        }

        return new DefinitionBootstrapResult(cleanupSource, privacyFromFile, rejections);
    }

    private static void VerifySignature(DefinitionKeyRing keys, string path, string signaturePath)
    {
        try
        {
            keys.Verify(File.ReadAllBytes(path), File.ReadAllText(signaturePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DefinitionRejectedException(DefinitionRejection.Unreadable, $"파일을 읽을 수 없습니다: {ex.Message}");
        }
    }
}
