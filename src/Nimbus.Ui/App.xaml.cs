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

        // 설치 관리자 호출: 창 없이 모든 설정을 되돌리고 종료 코드로 알린다(제거 시 '설정 되돌린 뒤 제거').
        if (CommandLineOptions.Parse(e.Args).RevertAll)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = RunRevertAllAsync();
            return;
        }

        var collector = new HealthSnapshotCollector(
            new WindowsSystemStatsReader(), new WindowsEventLogReader(),
            new EngineRegistryAdapter(new WindowsRegistry()), new SystemClock());
        var homeSource = new HomeStatusSource(collector, HistoryStore.CreateUserScope());
        var navigation = new NavigationService();
        var channel = new IpcElevatedBatchChannel(ElevationLauncherFactory.CreateDefault());
        var app = AppComposition.CreateDefault(channel, typeof(App).Assembly.GetName().Version ?? new Version(1, 0), LicenseProvider);
        _crashGuard = new CrashLoopGuard(CrashLoopGuard.DefaultPath());
        var shell = ShellComposition.Create(app, homeSource, navigation,
            new JsonUserSettingsStore(JsonUserSettingsStore.DefaultPath()), new WpfThemeApplier(), LicenseProvider, _crashGuard);
        new MainWindow { DataContext = shell }.Show();

        // 시작 후 일정 시간 살아 있으면 크래시 루프가 아니다. 정상 종료도 표시한다.
        _ = Task.Delay(CrashLoopGuard.StableAfter).ContinueWith(_ => _crashGuard.MarkStable(), TaskScheduler.Default);
    }

    private CrashLoopGuard? _crashGuard;

    protected override void OnExit(ExitEventArgs e)
    {
        _crashGuard?.MarkCleanExit();
        base.OnExit(e);
    }

    private async Task RunRevertAllAsync()
    {
        using var channel = new IpcElevatedBatchChannel(ElevationLauncherFactory.CreateDefault());
        int code = await RevertAllRunner.RunAsync(HistoryComposition.Create(channel), CancellationToken.None);
        Shutdown(code);
    }
}
