using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Nimbus.Core.Licensing;
using Nimbus.Modules.AppUpdate;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.ViewModels;

/// <summary>복원 지점 상태(고정 인포바 표시용).</summary>
public enum RestorePointStatus
{
    Unknown,
    Ready,
    Unavailable,
}

/// <summary>셸(내비게이션·온보딩·고정 인포바)과 설정(언어·테마·동의)의 뷰모델.</summary>
public sealed class ShellViewModel : ObservableObject
{
    public const int OnboardingStepCount = 2;

    private readonly LocalizationService _localization;
    private readonly IThemeApplier _themeApplier;
    private readonly IUserSettingsStore _settingsStore;
    private readonly INavigationService _navigation;
    private LocalizedOption<AppTheme> _selectedTheme;
    private LanguageOption _selectedLanguage;
    private UserSettings _settings;
    private bool _isOnboardingVisible;
    private int _onboardingStep = 1;
    private bool _consent;
    private RestorePointStatus _restorePointStatus;
    private int _interruptedSessionCount;
    private string _licenseText = string.Empty;
    private LicenseStatus? _license;

    public ShellViewModel(
        LocalizationService localization,
        IThemeApplier themeApplier,
        IUserSettingsStore settingsStore,
        INavigationService? navigation = null,
        Func<ShellViewModel, HomeViewModel>? homeFactory = null,
        Func<ShellViewModel, ScanFlowViewModel>? scanFlowFactory = null,
        Func<ShellViewModel, StartupAppsViewModel>? startupFactory = null,
        Func<ShellViewModel, CleanupViewModel>? cleanupFactory = null,
        Func<ShellViewModel, HistoryViewModel>? historyFactory = null,
        ILicenseProvider? licenseProvider = null,
        Func<ShellViewModel, PrivacyViewModel>? privacyFactory = null,
        Func<ShellViewModel, UpdatesViewModel>? updatesFactory = null,
        Func<ShellViewModel, LargeFilesViewModel>? largeFilesFactory = null,
        Func<ShellViewModel, PerformanceViewModel>? performanceFactory = null,
        Func<ShellViewModel, ScheduleViewModel>? scheduleFactory = null,
        CrashLoopGuard? crashGuard = null,
        SafeModeState? safeModeState = null,
        Action<string>? openLink = null)
    {
        // 3회 연속 비정상 종료 뒤의 실행은 안전 모드: 적용을 끄고 이력·롤백만 쓴다(security-and-release.md 6.1절).
        IsSafeMode = crashGuard?.BeginSession() ?? false;
        if (safeModeState is not null)
            safeModeState.IsActive = IsSafeMode;
        _localization = localization;
        _themeApplier = themeApplier;
        _settingsStore = settingsStore;
        _navigation = navigation ?? new NavigationService();
        _navigation.Navigated += OnNavigated;
        _localization.PropertyChanged += OnLocalizationChanged;

        Navigation =
        [
            new(localization, PageId.Home, "Nav_Home", ""),
            new(localization, PageId.Cleanup, "Nav_Cleanup", ""),
            new(localization, PageId.LargeFiles, "Nav_LargeFiles", ""),
            new(localization, PageId.Startup, "Nav_Startup", ""),
            new(localization, PageId.Privacy, "Nav_Privacy", ""),
            new(localization, PageId.Updates, "Nav_Updates", ""),
            new(localization, PageId.Performance, "Nav_Performance", ""),
            new(localization, PageId.Schedule, "Nav_Schedule", ""),
            new(localization, PageId.History, "Nav_History", ""),
        ];
        FooterNavigation = [new(localization, PageId.Settings, "Nav_Settings", "")];

        Languages =
        [
            new(LocalizationService.Korean, localization.GetString("Language_Korean", LocalizationService.Korean)),
            new(LocalizationService.English, localization.GetString("Language_English", LocalizationService.English)),
        ];
        _selectedLanguage = Languages.FirstOrDefault(l => l.Culture.Equals(localization.Culture)) ?? Languages[1];

        Themes =
        [
            new(localization, "Theme_System", AppTheme.System),
            new(localization, "Theme_Light", AppTheme.Light),
            new(localization, "Theme_Dark", AppTheme.Dark),
        ];
        _selectedTheme = Themes[0];

        NextCommand = new RelayCommand(() => OnboardingStep = OnboardingStepCount);
        BackCommand = new RelayCommand(() => OnboardingStep = 1);
        SkipCommand = new RelayCommand(Skip);
        StartCommand = new RelayCommand(CompleteOnboarding);
        ReplayOnboardingCommand = new RelayCommand(ReplayOnboarding);

        // 첫 실행 여부에 따라 온보딩 또는 홈으로 간다.
        _settings = settingsStore.Load();
        _consent = _settings.TelemetryConsent;
        RestoreLanguageAndTheme();
        _licenseText = _localization["Settings_LicenseLoading"];
        _ = LoadLicenseAsync(licenseProvider ?? new LocalLicenseProvider());
        _isOnboardingVisible = !_settings.OnboardingCompleted;
        ScanFlow = scanFlowFactory?.Invoke(this)
            ?? new ScanFlowViewModel(localization, new EmptyModuleOrchestrator(), new EmptyHomeStatusSource());
        StartupApps = startupFactory?.Invoke(this) ?? new StartupAppsViewModel(localization, new EmptyStartupAppsService());
        _navigation.Navigated += page =>
        {
            if (page == PageId.Startup)
                _ = StartupApps.LoadAsync();
        };
        Cleanup = cleanupFactory?.Invoke(this) ?? new CleanupViewModel(localization, new EmptyModuleOrchestrator());
        History = historyFactory?.Invoke(this) ?? new HistoryViewModel(localization, new EmptyHistoryService());
        Privacy = privacyFactory?.Invoke(this) ?? new PrivacyViewModel(localization, new EmptyModuleOrchestrator(), new NoRollbackService());
        Updates = updatesFactory?.Invoke(this)
            ?? new UpdatesViewModel(localization, new AppUpdateGuide(WinGetCatalogFactory.Create(ComWinGetCatalog.TryCreate, WinGetCatalogFactory.DefaultCachePath())), new WpfClipboardService(), new ShellLinkLauncher());
        LargeFiles = largeFilesFactory?.Invoke(this) ?? new LargeFilesViewModel(localization, new EmptyLargeFilesService());
        Performance = performanceFactory?.Invoke(this) ?? new PerformanceViewModel(localization, new EmptyModuleOrchestrator(), new NoRollbackService());
        var open = openLink ?? HomeViewModel.OpenInBrowser;
        HelpTopics =
        [
            new(localization, HelpTopicId.Registry, PageId.Startup, "https://support.microsoft.com/en-au/topic/microsoft-support-policy-for-the-use-of-registry-cleaning-utilities-0485f4df-9520-3691-2461-7b0fd54e8b3a", _navigation.Navigate, open),
            new(localization, HelpTopicId.Memory, PageId.Home, "https://learn.microsoft.com/en-us/sysinternals/downloads/rammap", _navigation.Navigate, open),
            new(localization, HelpTopicId.Prefetch, PageId.Cleanup, "https://learn.microsoft.com/en-us/answers/questions/2432551/can-i-delete-the-data-in-the-prefetch-folder", _navigation.Navigate, open),
            new(localization, HelpTopicId.Tcp, PageId.Performance, "https://learn.microsoft.com/en-us/archive/blogs/netgeeks/a-word-about-autotuninglevel-tcp-receive-auto-tuning-level-explained", _navigation.Navigate, open),
        ];
        Schedule = scheduleFactory?.Invoke(this)
            ?? new ScheduleViewModel(localization, new EmptyScheduleService(), () => _navigation.Navigate(PageId.History), () => _navigation.Navigate(PageId.Schedule));
        Schedule.NoticesChanged += RaiseInfoBarChanged;
        _ = Schedule.CheckAsync();
        ScanFlow.ApplyBlocked = IsSafeMode;
        Cleanup.ApplyBlocked = IsSafeMode;
        Home = homeFactory?.Invoke(this) ?? new HomeViewModel(localization, new EmptyHomeStatusSource(), StartScanFlow);
        _navigation.Navigate(PageId.Home);
    }

    /// <summary>S-16 설정 > 도움말의 '하지 않는 이유' 4행(F-27).</summary>
    public IReadOnlyList<HelpTopicViewModel> HelpTopics { get; }

    /// <summary>설정 > 도움말로 가서 해당 항목만 펼친 상태로 연다.</summary>
    public void OpenHelpTopic(HelpTopicId id)
    {
        foreach (var topic in HelpTopics)
            topic.IsExpanded = topic.Id == id;
        _navigation.Navigate(PageId.Settings);
    }
    /// <summary>크래시 루프 안전 모드. true면 적용 버튼이 꺼지고 이력·롤백만 쓸 수 있다.</summary>
    public bool IsSafeMode { get; }

    /// <summary>S-11 변경 이력·롤백.</summary>
    public HistoryViewModel History { get; }

    /// <summary>S-09 프라이버시.</summary>
    public PrivacyViewModel Privacy { get; }

    /// <summary>S-14 성능 설정.</summary>
    public PerformanceViewModel Performance { get; }

    /// <summary>S-12 예약 설정. 앱 시작 때 등록 상태를 점검해 안내를 셸 인포바에 올린다.</summary>
    public ScheduleViewModel Schedule { get; }

    /// <summary>다른 화면에서 페이지를 연다(예: 인포바 동작).</summary>
    public void Navigate(PageId page) => _navigation.Navigate(page);

    /// <summary>S-10 앱 업데이트 안내.</summary>
    public UpdatesViewModel Updates { get; }

    /// <summary>S-15 대용량 파일 탐색.</summary>
    public LargeFilesViewModel LargeFiles { get; }

    /// <summary>S-07 정리 모듈별 상세(공간 정리).</summary>
    public CleanupViewModel Cleanup { get; }

    /// <summary>S-03~S-06 원클릭 스캔·정리 흐름.</summary>
    public ScanFlowViewModel ScanFlow { get; }

    /// <summary>홈의 [스캔]: 흐름 화면으로 가서 스캔을 시작한다(진행 중이면 그대로 둔다).</summary>
    public void StartScanFlow()
    {
        _navigation.Navigate(PageId.Scan);
        _ = ScanFlow.StartAsync();
    }

    /// <summary>S-08 시작 프로그램 관리.</summary>
    public StartupAppsViewModel StartupApps { get; }

    /// <summary>S-02 홈 대시보드.</summary>
    public HomeViewModel Home { get; }

    public IReadOnlyList<NavigationItemViewModel> Navigation { get; }

    /// <summary>하단 고정 메뉴(설정).</summary>
    public IReadOnlyList<NavigationItemViewModel> FooterNavigation { get; }

    public IReadOnlyList<LanguageOption> Languages { get; }

    public IReadOnlyList<LocalizedOption<AppTheme>> Themes { get; }

    public ICommand NextCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand SkipCommand { get; }

    public ICommand StartCommand { get; }

    public ICommand ReplayOnboardingCommand { get; }

    public PageId CurrentPage => _navigation.Current;

    public NavigationItemViewModel? SelectedNavigation
    {
        get => Navigation.FirstOrDefault(n => n.Page == CurrentPage);
        set
        {
            if (value is not null)
            {
                _navigation.Navigate(value.Page);
            }
        }
    }

    public NavigationItemViewModel? SelectedFooterNavigation
    {
        get => FooterNavigation.FirstOrDefault(n => n.Page == CurrentPage);
        set
        {
            if (value is not null)
            {
                _navigation.Navigate(value.Page);
            }
        }
    }

    public bool IsHomeSelected => CurrentPage == PageId.Home;

    public bool IsSettingsSelected => CurrentPage == PageId.Settings;

    /// <summary>아직 구현되지 않은 페이지의 공통 자리 표시. 현재 모든 메뉴 페이지가 구현되어 있다.</summary>
    public bool IsPlaceholderPage => CurrentPage is not (PageId.Home or PageId.Settings or PageId.Scan or PageId.Cleanup
        or PageId.Startup or PageId.History or PageId.Privacy or PageId.Updates or PageId.LargeFiles or PageId.Performance or PageId.Schedule);

    public bool IsStartupPage => CurrentPage == PageId.Startup;

    public bool IsHistoryPage => CurrentPage == PageId.History;

    public bool IsCleanupPage => CurrentPage == PageId.Cleanup;

    public bool IsLargeFilesPage => CurrentPage == PageId.LargeFiles;

    public bool IsPrivacyPage => CurrentPage == PageId.Privacy;

    public bool IsUpdatesPage => CurrentPage == PageId.Updates;

    public bool IsPerformancePage => CurrentPage == PageId.Performance;

    public bool IsSchedulePage => CurrentPage == PageId.Schedule;

    public bool IsScanPage => CurrentPage == PageId.Scan;

    public string CurrentTitle =>
        CurrentPage == PageId.Scan
            ? _localization["Flow_Title"]
            : (Navigation.Concat(FooterNavigation).FirstOrDefault(n => n.Page == CurrentPage) ?? Navigation[0]).Title;

    public bool IsOnboardingVisible
    {
        get => _isOnboardingVisible;
        private set
        {
            if (SetProperty(ref _isOnboardingVisible, value))
            {
                OnPropertyChanged(nameof(IsShellVisible));
            }
        }
    }

    public bool IsShellVisible => !_isOnboardingVisible;

    public int OnboardingStep
    {
        get => _onboardingStep;
        private set
        {
            if (SetProperty(ref _onboardingStep, value))
            {
                OnPropertyChanged(nameof(IsOnboardingStep1));
                OnPropertyChanged(nameof(IsOnboardingStep2));
                OnPropertyChanged(nameof(OnboardingStepText));
            }
        }
    }

    public bool IsOnboardingStep1 => _onboardingStep == 1;

    public bool IsOnboardingStep2 => _onboardingStep == OnboardingStepCount;

    public string OnboardingStepText =>
        string.Format(_localization.Culture, _localization["Onboarding_Step"], _onboardingStep, OnboardingStepCount);

    /// <summary>F-28 동의 선택. 온보딩 중에는 완료할 때, 그 외에는 바꾸는 즉시 로컬 파일에 저장한다.</summary>
    public bool TelemetryConsent
    {
        get => _consent;
        set
        {
            if (SetProperty(ref _consent, value) && !IsOnboardingVisible)
            {
                Save(_settings with { TelemetryConsent = value });
            }
        }
    }

    /// <summary>정리 옵션: 휴지통 사용. 바꾸는 즉시 저장한다.</summary>
    public bool UseRecycleBin
    {
        get => _settings.UseRecycleBin;
        set
        {
            if (value != _settings.UseRecycleBin)
            {
                Save(_settings with { UseRecycleBin = value });
                OnPropertyChanged();
            }
        }
    }

    /// <summary>정리 옵션: 복원 지점 생성. 바꾸는 즉시 저장한다.</summary>
    public bool CreateRestorePoint
    {
        get => _settings.CreateRestorePoint;
        set
        {
            if (value != _settings.CreateRestorePoint)
            {
                Save(_settings with { CreateRestorePoint = value });
                OnPropertyChanged();
            }
        }
    }

    /// <summary>라이선스 행(읽기 전용). ILicenseProvider 상태를 표시한다.</summary>
    public string LicenseText
    {
        get => _licenseText;
        private set => SetProperty(ref _licenseText, value);
    }

    /// <summary>정보 행: 앱 버전.</summary>
    public string VersionText => typeof(ShellViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    private async Task LoadLicenseAsync(ILicenseProvider provider)
    {
        try
        {
            var status = await provider.GetStatusAsync().ConfigureAwait(true);
            _license = status;
            LicenseText = FormatLicense(status);
        }
        catch (Exception)
        {
            LicenseText = _localization["Settings_LicenseUnknown"];
        }
    }

    private string FormatLicense(LicenseStatus status) =>
        _localization[status.Edition == LicenseEdition.Pro ? "Settings_LicensePro" : "Settings_LicenseFree"];

    private void RestoreLanguageAndTheme()
    {
        if (_settings.Language is { } name)
        {
            var match = Languages.FirstOrDefault(l => l.Culture.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                _selectedLanguage = match;
                _localization.Culture = match.Culture;
            }
        }
        if (Enum.IsDefined(_settings.Theme))
        {
            _selectedTheme = Themes.First(t => t.Value == _settings.Theme);
            // 기본(시스템)은 앱 시작 상태 그대로이므로 저장된 테마가 다를 때만 적용한다.
            if (_settings.Theme != AppTheme.System)
                _themeApplier.Apply(_settings.Theme);
        }
    }

    public RestorePointStatus RestorePointStatus => _restorePointStatus;

    public int InterruptedSessionCount => _interruptedSessionCount;

    public void SetRestorePointStatus(RestorePointStatus status)
    {
        if (SetProperty(ref _restorePointStatus, status, nameof(RestorePointStatus)))
        {
            RaiseInfoBarChanged();
        }
    }

    public void SetInterruptedSessionCount(int count)
    {
        if (SetProperty(ref _interruptedSessionCount, Math.Max(0, count), nameof(InterruptedSessionCount)))
        {
            RaiseInfoBarChanged();
        }
    }

    /// <summary>예약 정리 안내. 이미 S-12에 있으면 화면이 직접 보여 주므로 셸 인포바에는 올리지 않는다.</summary>
    private ScheduleNotice? ShellScheduleNotice => CurrentPage == PageId.Schedule ? null : Schedule.FirstNotice;

    /// <summary>고정 인포바는 한 번에 1개만 보인다. 우선순위: 안전 모드 > 중단 세션 > 복원 지점 불가 > 예약 정리 안내.</summary>
    public bool IsInfoBarVisible => InfoBarCount > 0;

    public string InfoBarMessage =>
        IsSafeMode
            ? _localization["InfoBar_SafeMode"]
            : _interruptedSessionCount > 0
            ? string.Format(_localization.Culture, _localization["InfoBar_InterruptedSessions"], _interruptedSessionCount)
            : _restorePointStatus == RestorePointStatus.Unavailable
                ? _localization["InfoBar_RestorePointUnavailable"]
                : ShellScheduleNotice?.Text ?? string.Empty;

    /// <summary>인포바 동작 버튼(예약 정리 안내의 [다시 등록]·[조건 보기]). 다른 안내 중에는 비어 있다.</summary>
    public string InfoBarActionText =>
        IsSafeMode || _interruptedSessionCount > 0 || _restorePointStatus == RestorePointStatus.Unavailable ? string.Empty : ShellScheduleNotice?.ActionText ?? string.Empty;

    public bool HasInfoBarAction => InfoBarActionText.Length > 0;

    public ICommand? InfoBarActionCommand => HasInfoBarAction ? ShellScheduleNotice?.ActionCommand : null;

    public bool HasMoreInfoBars => InfoBarCount > 1;

    public string InfoBarMoreText => string.Format(_localization.Culture, _localization["InfoBar_MoreCount"], InfoBarCount - 1);

    private int InfoBarCount =>
        (IsSafeMode ? 1 : 0) + (_interruptedSessionCount > 0 ? 1 : 0) + (_restorePointStatus == RestorePointStatus.Unavailable ? 1 : 0)
        + (ShellScheduleNotice is not null ? 1 : 0);

    /// <summary>언어를 바꾸면 재시작 없이 모든 바인딩 문자열이 바뀐다.</summary>
    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value is not null && SetProperty(ref _selectedLanguage, value))
            {
                _localization.Culture = value.Culture;
                Save(_settings with { Language = value.Culture.Name });
            }
        }
    }

    public LocalizedOption<AppTheme> SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (value is not null && SetProperty(ref _selectedTheme, value))
            {
                _themeApplier.Apply(value.Value);
                Save(_settings with { Theme = value.Value });
            }
        }
    }

    private void Skip()
    {
        if (OnboardingStep < OnboardingStepCount)
        {
            OnboardingStep = OnboardingStepCount;
            return;
        }
        // 2단계에서 건너뛰면 '보내지 않음'으로 확정한다.
        _consent = false;
        OnPropertyChanged(nameof(TelemetryConsent));
        CompleteOnboarding();
    }

    private void CompleteOnboarding()
    {
        Save(_settings with { OnboardingCompleted = true, TelemetryConsent = _consent });
        IsOnboardingVisible = false;
        _navigation.Navigate(PageId.Home);
        RaiseNavigationChanged();
    }

    private void ReplayOnboarding()
    {
        OnboardingStep = 1;
        IsOnboardingVisible = true;
    }

    private void Save(UserSettings settings)
    {
        _settings = settings;
        _settingsStore.Save(settings);
    }

    private void OnNavigated(PageId page)
    {
        RaiseNavigationChanged();
        if (page == PageId.Cleanup)
        {
            _ = Cleanup.LoadAsync();
        }
        else if (page == PageId.History)
        {
            _ = History.LoadAsync();
        }
        else if (page == PageId.Privacy)
        {
            _ = Privacy.LoadAsync();
        }
        else if (page == PageId.Updates)
        {
            _ = Updates.LoadAsync();
        }
        else if (page == PageId.Performance)
        {
            _ = Performance.LoadAsync();
        }
        else if (page == PageId.Schedule)
        {
            _ = Schedule.LoadAsync();
        }
    }

    private void RaiseNavigationChanged()
    {
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(SelectedNavigation));
        OnPropertyChanged(nameof(SelectedFooterNavigation));
        OnPropertyChanged(nameof(IsHomeSelected));
        OnPropertyChanged(nameof(IsSettingsSelected));
        OnPropertyChanged(nameof(IsPlaceholderPage));
        OnPropertyChanged(nameof(IsScanPage));
        OnPropertyChanged(nameof(IsStartupPage));
        OnPropertyChanged(nameof(IsCleanupPage));
        OnPropertyChanged(nameof(IsLargeFilesPage));
        OnPropertyChanged(nameof(IsHistoryPage));
        OnPropertyChanged(nameof(IsPrivacyPage));
        OnPropertyChanged(nameof(IsUpdatesPage));
        OnPropertyChanged(nameof(IsPerformancePage));
        OnPropertyChanged(nameof(IsSchedulePage));
        RaiseInfoBarChanged();
        OnPropertyChanged(nameof(CurrentTitle));
    }

    private void RaiseInfoBarChanged()
    {
        OnPropertyChanged(nameof(IsInfoBarVisible));
        OnPropertyChanged(nameof(InfoBarMessage));
        OnPropertyChanged(nameof(HasMoreInfoBars));
        OnPropertyChanged(nameof(InfoBarMoreText));
        OnPropertyChanged(nameof(InfoBarActionText));
        OnPropertyChanged(nameof(HasInfoBarAction));
        OnPropertyChanged(nameof(InfoBarActionCommand));
    }

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CurrentTitle));
        OnPropertyChanged(nameof(OnboardingStepText));
        if (_license is { } license)
            LicenseText = FormatLicense(license);
        RaiseInfoBarChanged();
    }
}

/// <summary>언어 선택 항목. 언어 이름은 항상 해당 언어 표기(자국어 이름)로 보여 준다.</summary>
public sealed record LanguageOption(CultureInfo Culture, string DisplayName);
