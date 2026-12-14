using System.Globalization;
using System.Resources;
using Nimbus.Core.History;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-02 홈 카드가 가짜 상태 데이터로 바인딩되는지, 문자열이 두 언어 리소스에 있는지 확인한다.</summary>
public sealed class HomeViewModelTests
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private sealed class FakeSource(HealthSnapshot? health, SessionRecord? session) : IHomeStatusSource
    {
        public int Captures { get; private set; }

        public HealthSnapshot? CaptureHealth()
        {
            Captures++;
            return health;
        }

        public SessionRecord? LastApplySession() => session;
    }

    private static HealthSnapshot Health(int? crashes = 3) => new()
    {
        CapturedAt = DateTimeOffset.UtcNow,
        SystemVolume = "C:",
        DiskFreeBytes = 40L << 30,
        DiskTotalBytes = 200L << 30,
        MemoryTotalBytes = 16L << 30,
        MemoryAvailableBytes = 4L << 30,
        StartupItemCount = 7,
        UptimeSeconds = (2 * 86400) + (3 * 3600) + (5 * 60),
        StabilityWindowDays = 30,
        UnexpectedShutdowns = 0,
        DiskErrors = null,
        AppCrashes = crashes,
    };

    private static SessionRecord Session(RestorePointInfo? restore = null) => new()
    {
        SchemaVersion = HistorySchema.CurrentVersion,
        SessionId = "01TEST",
        Scope = SessionScope.User,
        Trigger = SessionTrigger.Manual,
        Kind = SessionKind.Apply,
        StartedAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
        AppVersion = "1.0.0",
        OsBuild = "26100",
        RestorePoint = restore,
        FreeSpace = new FreeSpaceInfo { Volume = "C:", BeforeBytes = 10L << 30, AfterBytes = 12L << 30 },
        Result = new SessionResult { Succeeded = 5, Skipped = 1, Failed = 1, NeedsAttention = 1 },
        Items = [],
    };

    private static HomeViewModel Create(CultureInfo culture, IHomeStatusSource source, Action? scan = null) =>
        new(new LocalizationService(Resources, culture), source, scan ?? (() => { }));

    [Fact]
    public void Cards_bind_values_from_fake_status()
    {
        var home = Create(LocalizationService.English, new FakeSource(Health(), Session(
            new RestorePointInfo { Status = Nimbus.Core.History.RestorePointStatus.Created, CreatedAt = DateTimeOffset.UtcNow })));

        Assert.True(home.HasHealth);
        Assert.Equal("40 GB free of 200 GB (C:)", home.DiskText);
        Assert.Equal(80, home.DiskUsedPercent);
        Assert.Equal("4 GB available of 16 GB", home.MemoryText);
        Assert.Equal(75, home.MemoryUsedPercent);
        Assert.Equal("7 enabled", home.StartupText);
        Assert.Equal("2d 3h 5m", home.UptimeText);
        Assert.Equal("Stability (last 30 days)", home.StabilityTitle);
        Assert.Equal("0", home.UnexpectedShutdownsText);
        Assert.Equal("Unavailable", home.DiskErrorsText); // 읽지 못한 값은 0과 구분한다
        Assert.Equal("3", home.AppCrashesText);
        Assert.True(home.HasLastResult);
        Assert.Contains("5 succeeded, 1 skipped, 2 failed or need attention", home.LastResultText);
        Assert.Equal("Space freed: 2 GB", home.LastFreedText);
        Assert.StartsWith("Created before the last apply", home.RestorePointText);
    }

    [Fact]
    public void Missing_data_shows_empty_states()
    {
        var home = Create(LocalizationService.Korean, new FakeSource(null, null));

        Assert.True(home.HasNoHealth);
        Assert.Equal("확인할 수 없음", home.DiskText);
        Assert.True(home.HasNoLastResult);
        Assert.Equal("아직 정리한 기록이 없습니다.", home.LastResultText);
        Assert.False(home.HasLastFreed);
        Assert.Equal("복원 지점 기록이 없습니다.", home.RestorePointText);
    }

    [Theory]
    [InlineData(Nimbus.Core.History.RestorePointStatus.Disabled, "System Protection is off")]
    [InlineData(Nimbus.Core.History.RestorePointStatus.SkippedByUser, "Skipped by you")]
    [InlineData(Nimbus.Core.History.RestorePointStatus.Failed, "Could not create")]
    public void Restore_point_status_maps_to_text(Nimbus.Core.History.RestorePointStatus status, string expected)
    {
        var home = Create(LocalizationService.English, new FakeSource(Health(), Session(new RestorePointInfo { Status = status })));
        Assert.StartsWith(expected, home.RestorePointText);
    }

    [Fact]
    public void Scan_button_invokes_entry_and_refresh_rereads_status()
    {
        var scans = 0;
        var source = new FakeSource(Health(), null);
        var home = Create(LocalizationService.English, source, () => scans++);

        home.StartScanCommand.Execute(null);
        home.RefreshCommand.Execute(null);

        Assert.Equal(1, scans);
        Assert.Equal(2, source.Captures);
    }

    [Fact]
    public void Language_switch_updates_card_text()
    {
        var localization = new LocalizationService(Resources, LocalizationService.Korean);
        var home = new HomeViewModel(localization, new FakeSource(Health(), null), () => { });
        Assert.Equal("7개 사용 중", home.StartupText);

        localization.Culture = LocalizationService.English;

        Assert.Equal("7 enabled", home.StartupText);
    }

    [Fact]
    public void Shell_exposes_home_and_scan_navigates_to_scan_flow()
    {
        var localization = new LocalizationService(Resources, LocalizationService.English);
        var shell = new ShellViewModel(localization, new NoopTheme(), new MemorySettingsStore { Current = new UserSettings { OnboardingCompleted = true } });

        shell.Home.StartScanCommand.Execute(null);

        Assert.Equal(PageId.Scan, shell.CurrentPage);
    }

    private sealed class NoopTheme : IThemeApplier
    {
        public void Apply(AppTheme theme) { }
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    public void All_home_strings_exist_in_each_language(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var localized = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
        var keys = new[]
        {
            "Home_ScanButton", "Home_ScanHint", "Home_Refresh", "Home_Unknown", "Home_StatusTitle", "Home_DiskLabel", "Home_DiskValue",
            "Home_MemoryLabel", "Home_MemoryValue", "Home_StartupLabel", "Home_StartupValue", "Home_UptimeLabel", "Home_UptimeValue",
            "Home_StabilityTitle", "Home_UnexpectedShutdownsLabel", "Home_DiskErrorsLabel", "Home_AppCrashesLabel", "Home_CountValue",
            "Home_LastResultTitle", "Home_LastResultNone", "Home_LastResultValue", "Home_LastFreedValue", "Home_RestoreTitle",
            "Home_RestoreNone", "Home_RestoreCreated", "Home_RestoreReused", "Home_RestoreDisabled", "Home_RestoreSkipped", "Home_RestoreFailed",
            "Home_FetchFailed", "Home_Win10Title", "Home_Win10SupportSupported", "Home_Win10SupportEsu", "Home_Win10SupportEnded", "Home_Req_tpm",
            "Home_Req_secureBoot", "Home_Req_uefi", "Home_Req_cpu", "Home_Req_ram", "Home_Req_storage", "Home_VerdictMet", "Home_VerdictNotMet",
            "Home_VerdictUnknown", "Home_BiosGuide", "Home_CheckTpmElevated", "Home_Win10Managed", "Home_RiskyTitle", "Home_Risky_wuauserv",
            "Home_Risky_antiSpyware", "Home_Risky_realtime", "Home_RiskyRestore", "Home_RiskyConfirm", "Home_RiskyRollbackWarning",
            "Home_RiskyConfirmYes", "Home_RiskyCancel", "Home_RiskyDone", "Home_RiskyFailed", "Home_DiskTileTitle", "Home_DiskMediaLabel",
            "Home_DiskLastOptLabel", "Home_DiskTrimLabel", "Home_DiskTrimOn", "Home_DiskTrimOff", "Home_DiskToday", "Home_DiskDaysAgo", "Home_DiskOk",
            "Home_DiskActionNeeded",
        };
        foreach (var key in keys)
        {
            Assert.False(string.IsNullOrEmpty(localized.GetString(key)), $"{cultureName}: {key}");
        }
    }
}
