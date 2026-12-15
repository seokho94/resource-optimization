using System.Resources;
using Nimbus.Core.Licensing;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private sealed class RecordingTheme : IThemeApplier
    {
        public AppTheme? Last { get; private set; }

        public void Apply(AppTheme theme) => Last = theme;
    }

    private sealed class FixedLicense(LicenseStatus status) : ILicenseProvider
    {
        public Task<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);

        public Task<bool> IsFeatureAllowedAsync(string featureKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private static ShellViewModel Create(IUserSettingsStore store, IThemeApplier? theme = null, ILicenseProvider? license = null) =>
        new(new LocalizationService(Resources, LocalizationService.Korean), theme ?? new NoopThemeApplier(), store,
            licenseProvider: license);

    [Fact]
    public void Settings_persist_across_restart_in_real_file()
    {
        var path = Path.Combine(_dir, "settings.json");
        var first = Create(new JsonUserSettingsStore(path));
        first.SelectedLanguage = first.Languages.First(l => l.Culture.Name == "en-US");
        first.SelectedTheme = first.Themes.First(t => t.Value == AppTheme.Dark);
        first.UseRecycleBin = false;
        first.CreateRestorePoint = false;

        var theme = new RecordingTheme();
        var second = Create(new JsonUserSettingsStore(path), theme);

        Assert.Equal("en-US", second.SelectedLanguage.Culture.Name);
        Assert.Equal(AppTheme.Dark, second.SelectedTheme.Value);
        Assert.Equal(AppTheme.Dark, theme.Last);
        Assert.False(second.UseRecycleBin);
        Assert.False(second.CreateRestorePoint);
    }

    [Fact]
    public void Defaults_use_recycle_bin_and_restore_point()
    {
        var shell = Create(new MemorySettingsStore());
        Assert.True(shell.UseRecycleBin);
        Assert.True(shell.CreateRestorePoint);
        Assert.Equal(AppTheme.System, shell.SelectedTheme.Value);
    }

    [Fact]
    public void License_row_shows_provider_status()
    {
        var pro = Create(new MemorySettingsStore(), license: new FixedLicense(new(LicenseEdition.Pro, LicenseSource.Local, null)));
        Assert.Equal("개인용 (Pro)", pro.LicenseText);

        var free = Create(new MemorySettingsStore(), license: new FixedLicense(new(LicenseEdition.Free, LicenseSource.Local, null)));
        Assert.Equal("무료", free.LicenseText);
    }

    [Fact]
    public void Default_license_provider_is_personal_pro()
    {
        Assert.Equal("개인용 (Pro)", Create(new MemorySettingsStore()).LicenseText);
    }

    [Fact]
    public void Help_section_has_four_rows_with_paired_strings()
    {
        var shell = Create(new MemorySettingsStore());
        Assert.Equal([HelpTopicId.Registry, HelpTopicId.Memory, HelpTopicId.Prefetch, HelpTopicId.Tcp], shell.HelpTopics.Select(t => t.Id));

        foreach (var culture in new[] { LocalizationService.Korean, LocalizationService.English })
            foreach (var topic in shell.HelpTopics)
                foreach (var part in new[] { "Title", "Conclusion", "Why", "Alt", "AltButton" })
                    Assert.False(string.IsNullOrWhiteSpace(Resources.GetString($"Help_{topic.Id}_{part}", culture)), $"{culture.Name} {topic.Id} {part}");

        Assert.All(shell.HelpTopics, t => Assert.StartsWith("https://", t.EvidenceUrl));
        Assert.All(shell.HelpTopics, t => Assert.InRange(t.Why.Split('\n').Length, 1, 3));
    }

    [Theory]
    [InlineData(HelpTopicId.Registry, PageId.Startup)]
    [InlineData(HelpTopicId.Memory, PageId.Home)]
    [InlineData(HelpTopicId.Prefetch, PageId.Cleanup)]
    [InlineData(HelpTopicId.Tcp, PageId.Performance)]
    public void Help_alternative_link_navigates_to_the_page(HelpTopicId id, PageId expected)
    {
        var navigation = new NavigationService();
        var shell = new ShellViewModel(new LocalizationService(Resources, LocalizationService.Korean), new NoopThemeApplier(),
            new MemorySettingsStore { Current = new UserSettings { OnboardingCompleted = true } }, navigation);
        // 목적지와 다른 곳에서 시작해 이동이 실제로 일어났는지 본다.
        navigation.Navigate(PageId.Settings);

        shell.HelpTopics.Single(t => t.Id == id).OpenAlternativeCommand.Execute(null);

        Assert.Equal(expected, shell.CurrentPage);
    }

    [Fact]
    public void Help_evidence_link_opens_the_source_url()
    {
        var opened = new List<string>();
        var shell = new ShellViewModel(new LocalizationService(Resources, LocalizationService.Korean), new NoopThemeApplier(),
            new MemorySettingsStore(), openLink: opened.Add);

        shell.HelpTopics[1].OpenEvidenceCommand.Execute(null);

        Assert.Equal([shell.HelpTopics[1].EvidenceUrl], opened);
    }

    [Fact]
    public void Home_memory_why_not_link_opens_settings_with_only_the_memory_row_expanded()
    {
        var navigation = new NavigationService();
        var shell = new ShellViewModel(new LocalizationService(Resources, LocalizationService.Korean), new NoopThemeApplier(),
            new MemorySettingsStore { Current = new UserSettings { OnboardingCompleted = true } }, navigation,
            s => new HomeViewModel(LocalizationService.Instance, new EmptyHomeStatusSource(), () => { },
                openMemoryWhyNot: () => s.OpenHelpTopic(HelpTopicId.Memory)));
        Assert.Equal(PageId.Home, shell.CurrentPage);
        Assert.All(shell.HelpTopics, t => Assert.False(t.IsExpanded));

        shell.Home.OpenMemoryWhyNotCommand.Execute(null);

        Assert.Equal(PageId.Settings, shell.CurrentPage);
        Assert.Equal([HelpTopicId.Memory], shell.HelpTopics.Where(t => t.IsExpanded).Select(t => t.Id));
    }
}
