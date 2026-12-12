using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Cleanup;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>앱 구성(AppComposition): 레지스트리 등록, 스캔→미리보기→적용→이력 통합 흐름, 정의 파일 검증 실패 시 내장 기본값.</summary>
public sealed class AppCompositionTests : IDisposable
{
    private const string AdKey = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-app-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class FakeChannel : IElevatedBatchChannel
    {
        public List<ApplyBatchPayload> Batches { get; } = [];

        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct)
        {
            Batches.Add(payload);
            return Task.FromResult(new ElevatedBatchResult(ElevatedBatchStatus.Completed, new IpcResponse { Seq = 1, Ok = true }));
        }
    }

    private (AppServices Services, HistoryStore Store, FakeChannel Channel) Create()
    {
        var store = new HistoryStore(Path.Combine(_root, "history"));
        var channel = new FakeChannel();
        var services = AppComposition.Create(new AppCompositionInputs(
            _env.CreateScanContext, _ => _env.CreateMutationContext(), _env.CreatePreviewContext(),
            store, channel, _env.Clock, new DefinitionBootstrapResult(DefinitionSource.Builtin, false, []), new EmptyHistoryService()));
        return (services, store, channel);
    }

    [Fact]
    public void Every_registered_module_matches_its_module_attribute()
    {
        var (services, _, _) = Create();

        // Create()는 클래스의 Descriptor가 [Module] 특성과 다르면 예외를 던진다(스캔이 모두 실패하는 원인이 된다).
        Assert.All(services.Registry.Modules, m => Assert.NotNull(m.Create()));
    }

    [Fact]
    public void Registry_contains_the_cleanup_privacy_and_startup_modules()
    {
        var (services, _, _) = Create();

        var ids = services.Registry.Modules.Select(m => m.Descriptor.Id).ToHashSet();
        // F-16(상태 요약)은 모듈이 아니라 HealthSnapshotCollector(홈 화면)가 맡는다.
        Assert.Superset(new HashSet<string> { "F-02", "F-03", "F-04", "F-05", "F-10", "F-06", "F-07" }, ids);
    }

    [Fact]
    public async Task Scan_preview_apply_runs_with_the_real_modules_and_saves_history()
    {
        _env.Registry.Seed("HKCU", "64", AdKey, "Enabled", "REG_DWORD", BitConverter.GetBytes(1u));
        var (services, store, _) = Create();
        IModuleOrchestrator orchestrator = services.Orchestrator;

        IReadOnlyList<ModuleScanOutcome> scans = await orchestrator.ScanAsync(null, CancellationToken.None);
        ModuleScanOutcome privacy = Assert.Single(scans, s => s.Descriptor.Id == "F-10");
        Assert.True(privacy.Scan is not null, privacy.ErrorCode);

        var selections = new Dictionary<string, Selection> { ["F-10"] = ModuleOrchestrator.DefaultSelection(privacy.Scan!) };
        ApplyPlan plan = await orchestrator.PreviewAsync(scans, selections, null, CancellationToken.None);
        Assert.True(plan.ChangeCount > 0);

        ApplyReport report = await orchestrator.ApplyAsync(plan, SessionTrigger.Manual, null, CancellationToken.None);

        Assert.True(report.UserSucceeded > 0);
        Assert.Equal(0u, BitConverter.ToUInt32(_env.Registry.GetValue("HKCU", "64", AdKey, "Enabled").Bytes!));
        Assert.NotEmpty(store.ListSessionFiles());
    }

    [Fact]
    public void Failed_signature_check_keeps_the_builtin_definitions()
    {
        string directory = Path.Combine(_root, "definitions");
        Directory.CreateDirectory(directory);
        CleanupRulesFile before = CleanupRuleCatalog.Current;
        File.WriteAllText(Path.Combine(directory, "cleanup-rules.json"), "{}");
        File.WriteAllText(Path.Combine(directory, "cleanup-rules.json.sig"), "unknown-key\nAAAA");
        File.WriteAllText(Path.Combine(directory, "registry-map.json"), "{}");
        File.WriteAllText(Path.Combine(directory, "registry-map.json.sig"), "unknown-key\nAAAA");

        DefinitionBootstrapResult result = DefinitionBootstrap.Apply(
            DefinitionKeyRing.Production, directory, new Version(1, 0), new InMemoryHighWaterStore());

        Assert.Equal(DefinitionSource.Builtin, result.CleanupRulesSource);
        Assert.False(result.PrivacyMapFromFile);
        Assert.Equal(2, result.Rejections.Count);
        Assert.All(result.Rejections, r => Assert.Equal(DefinitionRejection.UnknownKey, r.Reason));
        Assert.Same(before, CleanupRuleCatalog.Current);
    }

    [Fact]
    public void Missing_definition_files_use_the_builtin_defaults()
    {
        DefinitionBootstrapResult result = DefinitionBootstrap.Apply(
            DefinitionKeyRing.Production, Path.Combine(_root, "none"), new Version(1, 0), new InMemoryHighWaterStore());

        Assert.Equal(DefinitionSource.Builtin, result.CleanupRulesSource);
        Assert.False(result.PrivacyMapFromFile);
    }

    private static Nimbus.Ui.Localization.LocalizationService Korean() => new(
        new System.Resources.ResourceManager("Nimbus.Ui.Resources.Strings", typeof(Nimbus.Ui.Localization.LocalizationService).Assembly),
        Nimbus.Ui.Localization.LocalizationService.Korean);

    [Fact]
    public void Composition_uses_the_orchestrator_backed_startup_services()
    {
        var (services, _, _) = Create();

        Assert.IsType<OrchestratorStartupAppsService>(services.StartupApps);
        Assert.IsType<OrchestratorScheduledTasksService>(services.ScheduledTasks);
    }

    [Fact]
    public async Task Startup_view_model_lists_a_fake_registry_run_entry_with_a_description_from_the_top_30()
    {
        _env.Registry.Seed("HKCU", "64", @"Software\Microsoft\Windows\CurrentVersion\Run", "TouchEnKey", "REG_SZ",
            System.Text.Encoding.Unicode.GetBytes(@"C:\Program Files\RaonSecure\TouchEnKey.exe"));
        var (services, _, _) = Create();
        var vm = services.CreateStartupAppsViewModel(Korean());

        await vm.LoadAsync(TestContext.Current.CancellationToken);

        var row = Assert.Single(vm.Items, r => r.Name == "TouchEnKey");
        Assert.NotNull(row.Description);
        Assert.StartsWith("security.", row.Description!.Entry.Id, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(row.DescriptionText));
    }

    [Fact]
    public async Task Scheduled_tasks_view_model_lists_user_tasks_and_marks_microsoft_tasks_as_not_changeable()
    {
        _env.Tasks.Add(@"\ContosoUpdater",
            "<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers><Principals><Principal><UserId>S-1-5-21-test</UserId></Principal></Principals><Actions><Exec><Command>C:\\a.exe</Command></Exec></Actions></Task>");
        var (services, _, _) = Create();
        var vm = services.CreateStartupAppsViewModel(Korean());
        await vm.ScheduledTasks.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Contains(vm.ScheduledTasks.Items, r => r.Name == "ContosoUpdater" && !r.IsProtected);

        var system = new Nimbus.Ui.ViewModels.ScheduledTaskViewModel(
            new ScheduledTaskEntry(@"\Microsoft\Windows\Shell\Thing", "Thing", @"\Microsoft\Windows\Shell\Thing", null, true, true, true));
        Assert.True(system.IsProtected);
        Assert.False(system.CanToggle);
    }

    [Fact]
    public void App_and_composition_do_not_use_the_empty_stand_ins()
    {
        string ui = Path.Combine(FindRepoRoot(), "src", "Nimbus.Ui");
        foreach (string file in new[] { Path.Combine(ui, "App.xaml.cs"), Path.Combine(ui, "Services", "AppComposition.cs") })
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("EmptyModuleOrchestrator", text, StringComparison.Ordinal);
            Assert.DoesNotContain("NoRollbackService", text, StringComparison.Ordinal);
            Assert.DoesNotContain("EmptyStartupAppsService", text, StringComparison.Ordinal);
            Assert.DoesNotContain("EmptyScheduledTasksService", text, StringComparison.Ordinal);
        }
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Nimbus.slnx")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("저장소 루트를 찾을 수 없습니다.");
    }
}
