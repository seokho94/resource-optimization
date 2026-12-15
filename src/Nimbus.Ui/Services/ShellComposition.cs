using Nimbus.Core.Licensing;
using Nimbus.Ui.Localization;
using Nimbus.Ui.ViewModels;

namespace Nimbus.Ui.Services;

/// <summary>셸 뷰모델 조립. App과 STA 창 생성 테스트가 같은 경로를 쓰도록 한곳에 둔다(새 페이지는 여기에 더한다).</summary>
public static class ShellComposition
{
    public static ShellViewModel Create(
        AppServices app,
        IHomeStatusSource homeSource,
        INavigationService navigation,
        IUserSettingsStore settingsStore,
        IThemeApplier themeApplier,
        ILicenseProvider licenseProvider,
        CrashLoopGuard? crashGuard = null) =>
        new(LocalizationService.Instance, themeApplier, settingsStore, navigation,
            s => new HomeViewModel(LocalizationService.Instance, homeSource, s.StartScanFlow, app.HomeInsights, app.RiskyRestorer,
                () => navigation.Navigate(PageId.Performance), HomeViewModel.OpenInBrowser,
                openMemoryWhyNot: () => s.OpenHelpTopic(HelpTopicId.Memory)),
            _ => new ScanFlowViewModel(LocalizationService.Instance, app.Orchestrator, homeSource),
            cleanupFactory: _ => new CleanupViewModel(LocalizationService.Instance, app.Orchestrator),
            privacyFactory: _ => new PrivacyViewModel(LocalizationService.Instance, app.Orchestrator, app.Rollback),
            startupFactory: _ => app.CreateStartupAppsViewModel(LocalizationService.Instance),
            performanceFactory: _ => new PerformanceViewModel(LocalizationService.Instance, app.Orchestrator, app.Rollback),
            historyFactory: _ => new HistoryViewModel(LocalizationService.Instance, app.History),
            licenseProvider: licenseProvider,
            largeFilesFactory: _ => new LargeFilesViewModel(LocalizationService.Instance, app.LargeFiles ?? new EmptyLargeFilesService()),
            scheduleFactory: s => new ScheduleViewModel(LocalizationService.Instance, app.Schedule,
                () => s.Navigate(PageId.History), () => s.Navigate(PageId.Schedule)),
            crashGuard: crashGuard, safeModeState: app.SafeMode);
}
