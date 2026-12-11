using System.Windows;
using Nimbus.Core.Licensing;
using Nimbus.Engine.Abstractions;
using Nimbus.Modules.Health;
using Nimbus.Platform.Windows.Events;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Storage;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Nimbus.Ui.Views;

namespace Nimbus.Ui;

/// <summary>WPF 응용 프로그램 진입점. 셸 창을 띄운다.</summary>
public partial class App : Application
{
    /// <summary>라이선스 공급자(architecture B-7 교체 지점). 개인용은 항상 Pro.</summary>
    public static ILicenseProvider LicenseProvider { get; } = new LocalLicenseProvider();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var collector = new HealthSnapshotCollector(
            new WindowsSystemStatsReader(), new WindowsEventLogReader(),
            new EngineRegistryAdapter(new WindowsRegistry()), new SystemClock());
        var homeSource = new HomeStatusSource(collector, HistoryStore.CreateUserScope());
        var navigation = new NavigationService();
        var shell = new ShellViewModel(LocalizationService.Instance, new WpfThemeApplier(),
            new JsonUserSettingsStore(JsonUserSettingsStore.DefaultPath()), navigation,
            s => new HomeViewModel(LocalizationService.Instance, homeSource, s.StartScanFlow),
            // 모듈 레지스트리·스캔 컨텍스트 연결(M1 모듈 화면 작업)이 끝나기 전까지는 빈 오케스트레이터를 쓴다.
            _ => new ScanFlowViewModel(LocalizationService.Instance, new EmptyModuleOrchestrator(), homeSource),
            licenseProvider: LicenseProvider);
        new MainWindow { DataContext = shell }.Show();
    }
}
