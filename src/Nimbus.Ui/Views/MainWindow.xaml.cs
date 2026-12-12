using System.Windows;
using Nimbus.Ui.ViewModels;

namespace Nimbus.Ui.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnStartupAppsTab(object sender, RoutedEventArgs e) => SetStartupTab(sender, StartupTab.Apps);

    private void OnStartupScheduledTab(object sender, RoutedEventArgs e) => SetStartupTab(sender, StartupTab.ScheduledTasks);

    private static void SetStartupTab(object sender, StartupTab tab)
    {
        if (sender is FrameworkElement { DataContext: StartupAppsViewModel vm })
            vm.Tab = tab;
    }
}
