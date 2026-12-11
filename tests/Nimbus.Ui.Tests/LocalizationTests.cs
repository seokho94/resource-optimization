using System.Globalization;
using System.Resources;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

public sealed class LocalizationTests
{
    private sealed class FakeThemeApplier : IThemeApplier
    {
        public List<AppTheme> Applied { get; } = [];

        public void Apply(AppTheme theme) => Applied.Add(theme);
    }

    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private static ShellViewModel CreateShell(CultureInfo culture, out LocalizationService localization, out FakeThemeApplier theme)
    {
        localization = new LocalizationService(Resources, culture);
        theme = new FakeThemeApplier();
        return new ShellViewModel(localization, theme, new MemorySettingsStore { Current = new UserSettings { OnboardingCompleted = true } });
    }

    [Fact]
    public void Switching_language_changes_string_resources()
    {
        var shell = CreateShell(LocalizationService.Korean, out var localization, out _);
        Assert.Equal("홈", localization["Nav_Home"]);

        shell.SelectedLanguage = shell.Languages.Single(l => l.Culture.Equals(LocalizationService.English));

        Assert.Equal("Home", localization["Nav_Home"]);
        Assert.Equal("Home", shell.Navigation[0].Title);
        Assert.Equal("Light", shell.Themes.Single(t => t.Value == AppTheme.Light).DisplayName);
    }

    [Fact]
    public void Switching_language_raises_binding_notifications()
    {
        var shell = CreateShell(LocalizationService.Korean, out var localization, out _);
        var raised = new List<string?>();
        localization.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var titleChanged = false;
        shell.Navigation[0].PropertyChanged += (_, e) => titleChanged |= e.PropertyName == nameof(NavigationItemViewModel.Title);

        shell.SelectedLanguage = shell.Languages.Single(l => l.Culture.Equals(LocalizationService.English));

        Assert.Contains("Item[]", raised);
        Assert.True(titleChanged);
    }

    [Fact]
    public void Language_names_stay_in_their_own_language()
    {
        var shell = CreateShell(LocalizationService.English, out _, out _);
        Assert.Equal("한국어", shell.Languages[0].DisplayName);
        Assert.Equal("English", shell.Languages[1].DisplayName);
    }

    [Fact]
    public void Selecting_theme_applies_it()
    {
        var shell = CreateShell(LocalizationService.Korean, out _, out var theme);
        shell.SelectedTheme = shell.Themes.Single(t => t.Value == AppTheme.Dark);
        shell.SelectedTheme = shell.Themes.Single(t => t.Value == AppTheme.System);
        Assert.Equal(new[] { AppTheme.Dark, AppTheme.System }, theme.Applied);
    }

    [Fact]
    public void Navigation_selection_toggles_pages()
    {
        var shell = CreateShell(LocalizationService.Korean, out _, out _);
        Assert.True(shell.IsHomeSelected);
        shell.SelectedFooterNavigation = shell.FooterNavigation[0];
        Assert.True(shell.IsSettingsSelected);
        Assert.False(shell.IsHomeSelected);
    }

    [Fact]
    public void Missing_key_returns_the_key()
    {
        var localization = new LocalizationService(Resources, LocalizationService.English);
        Assert.Equal("No_Such_Key", localization["No_Such_Key"]);
    }

    [Theory]
    [InlineData("ko-KR")]
    [InlineData("en-US")]
    public void Every_neutral_key_exists_in_each_language(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var neutral = Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        var localized = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
        foreach (System.Collections.DictionaryEntry entry in neutral)
        {
            Assert.NotNull(localized.GetString((string)entry.Key));
        }
    }
}