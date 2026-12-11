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
            _ => new HomeViewModel(LocalizationService.Instance, homeSource, () => navigation.Navigate(PageId.Cleanup)));
        new MainWindow { DataContext = shell }.Show();
    }
}
