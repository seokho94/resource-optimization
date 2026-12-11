using System.Globalization;
using Nimbus.Ui.Localization;

namespace Nimbus.Ui.ViewModels;

/// <summary>셸(내비게이션 + 페이지 2개)과 설정(언어·테마)의 뷰모델.</summary>
public sealed class ShellViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly IThemeApplier _themeApplier;
    private NavigationItemViewModel _selectedNavigation;
    private LocalizedOption<AppTheme> _selectedTheme;
    private LanguageOption _selectedLanguage;

    public ShellViewModel(LocalizationService localization, IThemeApplier themeApplier)
    {
        _localization = localization;
        _themeApplier = themeApplier;

        Navigation =
        [
            new(localization, PageId.Home, "Nav_Home", "\uE80F"),
            new(localization, PageId.Settings, "Nav_Settings", "\uE713"),
        ];
        _selectedNavigation = Navigation[0];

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
    }

    public IReadOnlyList<NavigationItemViewModel> Navigation { get; }

    public IReadOnlyList<LanguageOption> Languages { get; }

    public IReadOnlyList<LocalizedOption<AppTheme>> Themes { get; }

    public NavigationItemViewModel SelectedNavigation
    {
        get => _selectedNavigation;
        set
        {
            if (value is not null && SetProperty(ref _selectedNavigation, value))
            {
                OnPropertyChanged(nameof(IsHomeSelected));
                OnPropertyChanged(nameof(IsSettingsSelected));
            }
        }
    }

    public bool IsHomeSelected => _selectedNavigation.Page == PageId.Home;

    public bool IsSettingsSelected => _selectedNavigation.Page == PageId.Settings;

    /// <summary>언어를 바꾸면 재시작 없이 모든 바인딩 문자열이 바뀐다.</summary>
    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value is not null && SetProperty(ref _selectedLanguage, value))
            {
                _localization.Culture = value.Culture;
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
            }
        }
    }
}

/// <summary>언어 선택 항목. 언어 이름은 항상 해당 언어 표기(자국어 이름)로 보여 준다.</summary>
public sealed record LanguageOption(CultureInfo Culture, string DisplayName);