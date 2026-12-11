using System.Windows;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Nimbus.Ui.Views;

namespace Nimbus.Ui;

/// <summary>WPF 응용 프로그램 진입점. 셸 창을 띄운다.</summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var shell = new ShellViewModel(LocalizationService.Instance, new WpfThemeApplier(),
            new JsonUserSettingsStore(JsonUserSettingsStore.DefaultPath()));
        new MainWindow { DataContext = shell }.Show();
    }
}