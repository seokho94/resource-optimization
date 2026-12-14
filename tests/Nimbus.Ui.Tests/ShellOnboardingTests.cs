using System.Globalization;
using System.Resources;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

internal sealed class MemorySettingsStore : IUserSettingsStore
{
    public UserSettings Current { get; set; } = new();

    public int SaveCount { get; private set; }

    public UserSettings Load() => Current;

    public void Save(UserSettings settings)
    {
        Current = settings;
        SaveCount++;
    }
}

internal sealed class NoopThemeApplier : IThemeApplier
{
    public void Apply(AppTheme theme)
    {
    }
}

public sealed class ShellOnboardingTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static ShellViewModel CreateShell(IUserSettingsStore store, CultureInfo? culture = null) =>
        new(new LocalizationService(Resources, culture ?? LocalizationService.Korean), new NoopThemeApplier(), store);

    private static MemorySettingsStore Completed() => new() { Current = new UserSettings { OnboardingCompleted = true } };

    [Fact]
    public void First_run_shows_onboarding_and_hides_shell()
    {
        var shell = CreateShell(new MemorySettingsStore());
        Assert.True(shell.IsOnboardingVisible);
        Assert.False(shell.IsShellVisible);
        Assert.True(shell.IsOnboardingStep1);
        Assert.False(shell.TelemetryConsent);
    }

    [Fact]
    public void Returning_user_goes_straight_to_home()
    {
        var shell = CreateShell(Completed());
        Assert.False(shell.IsOnboardingVisible);
        Assert.True(shell.IsShellVisible);
        Assert.Equal(PageId.Home, shell.CurrentPage);
        Assert.True(shell.IsHomeSelected);
    }

    [Fact]
    public void Finishing_onboarding_saves_consent_and_opens_home()
    {
        var store = new MemorySettingsStore();
        var shell = CreateShell(store);
        shell.NextCommand.Execute(null);
        Assert.True(shell.IsOnboardingStep2);
        shell.TelemetryConsent = true;
        Assert.Equal(0, store.SaveCount);

        shell.StartCommand.Execute(null);

        Assert.False(shell.IsOnboardingVisible);
        Assert.Equal(PageId.Home, shell.CurrentPage);
        Assert.True(store.Current.OnboardingCompleted);
        Assert.True(store.Current.TelemetryConsent);
    }

    [Fact]
    public void Skipping_step_two_confirms_no_consent()
    {
        var store = new MemorySettingsStore();
        var shell = CreateShell(store);
        shell.SkipCommand.Execute(null);
        Assert.True(shell.IsOnboardingStep2);
        shell.TelemetryConsent = true;
        shell.SkipCommand.Execute(null);

        Assert.False(shell.TelemetryConsent);
        Assert.True(store.Current.OnboardingCompleted);
        Assert.False(store.Current.TelemetryConsent);
    }

    [Fact]
    public void Changing_consent_in_settings_saves_immediately()
    {
        var store = Completed();
        var shell = CreateShell(store);
        shell.TelemetryConsent = true;
        Assert.True(store.Current.TelemetryConsent);
        Assert.True(store.Current.OnboardingCompleted);
    }

    [Fact]
    public void Replaying_onboarding_keeps_completion()
    {
        var store = Completed();
        var shell = CreateShell(store);
        shell.ReplayOnboardingCommand.Execute(null);
        Assert.True(shell.IsOnboardingVisible);
        Assert.True(shell.IsOnboardingStep1);
        Assert.True(store.Current.OnboardingCompleted);
    }

    [Fact]
    public void Navigation_has_nine_pages_and_footer_settings()
    {
        var shell = CreateShell(Completed());
        Assert.Equal(
            new[] { PageId.Home, PageId.Cleanup, PageId.LargeFiles, PageId.Startup, PageId.Privacy, PageId.Updates, PageId.Performance, PageId.Schedule, PageId.History },
            shell.Navigation.Select(n => n.Page));
        Assert.Equal(PageId.Settings, Assert.Single(shell.FooterNavigation).Page);

        shell.SelectedNavigation = shell.Navigation.Single(n => n.Page == PageId.Privacy);
        Assert.Equal(PageId.Privacy, shell.CurrentPage);
        Assert.False(shell.IsPlaceholderPage);
        Assert.True(shell.IsPrivacyPage);
        Assert.Equal("프라이버시", shell.CurrentTitle);
        Assert.Null(shell.SelectedFooterNavigation);

        shell.SelectedNavigation = shell.Navigation.Single(n => n.Page == PageId.Updates);
        Assert.Equal(PageId.Updates, shell.CurrentPage);
        Assert.False(shell.IsPlaceholderPage);
        Assert.True(shell.IsUpdatesPage);

        // 정리·시작 프로그램은 화면이 있어 자리 표시가 아니다.
        shell.SelectedNavigation = shell.Navigation[1];
        Assert.False(shell.IsPlaceholderPage);
        Assert.True(shell.IsCleanupPage);

        shell.SelectedNavigation = shell.Navigation.Single(n => n.Page == PageId.Startup);
        Assert.Equal(PageId.Startup, shell.CurrentPage);
        Assert.False(shell.IsPlaceholderPage);
        Assert.True(shell.IsStartupPage);
        Assert.Equal("시작 프로그램", shell.CurrentTitle);

        shell.SelectedNavigation = shell.Navigation.Single(n => n.Page == PageId.LargeFiles);
        Assert.False(shell.IsPlaceholderPage);
        Assert.True(shell.IsLargeFilesPage);
        Assert.Equal("대용량 파일", shell.CurrentTitle);
    }

    [Fact]
    public void Info_bar_shows_one_message_by_priority_and_counts_the_rest()
    {
        var shell = CreateShell(Completed(), LocalizationService.English);
        Assert.False(shell.IsInfoBarVisible);

        shell.SetRestorePointStatus(RestorePointStatus.Unavailable);
        Assert.True(shell.IsInfoBarVisible);
        Assert.False(shell.HasMoreInfoBars);

        shell.SetInterruptedSessionCount(2);
        Assert.Contains("2 interrupted", shell.InfoBarMessage);
        Assert.True(shell.HasMoreInfoBars);
        Assert.Contains("1 more", shell.InfoBarMoreText);

        shell.SetInterruptedSessionCount(0);
        shell.SetRestorePointStatus(RestorePointStatus.Ready);
        Assert.False(shell.IsInfoBarVisible);
    }

    [Fact]
    public void Consent_is_written_to_and_read_from_the_local_settings_file()
    {
        var path = Path.Combine(_dir, "nested", "settings.json");
        var store = new JsonUserSettingsStore(path);
        Assert.False(store.Load().TelemetryConsent);

        store.Save(new UserSettings { OnboardingCompleted = true, TelemetryConsent = true });

        Assert.True(File.Exists(path));
        var reread = new JsonUserSettingsStore(path).Load();
        Assert.True(reread.OnboardingCompleted);
        Assert.True(reread.TelemetryConsent);
    }

    [Fact]
    public void Shell_persists_consent_through_the_file_store()
    {
        var path = Path.Combine(_dir, "settings.json");
        var first = CreateShell(new JsonUserSettingsStore(path));
        first.NextCommand.Execute(null);
        first.TelemetryConsent = true;
        first.StartCommand.Execute(null);

        var second = CreateShell(new JsonUserSettingsStore(path));
        Assert.False(second.IsOnboardingVisible);
        Assert.True(second.TelemetryConsent);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"schemaVersion\":99,\"telemetryConsent\":true}")]
    public void Corrupt_or_newer_file_falls_back_to_no_consent(string content)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, content);
        var settings = new JsonUserSettingsStore(path).Load();
        Assert.False(settings.TelemetryConsent);
        Assert.False(settings.OnboardingCompleted);
    }
}
