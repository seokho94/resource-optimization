using System.ComponentModel;
using Nimbus.Ui.Localization;

namespace Nimbus.Ui.ViewModels;

public enum PageId
{
    Home,
    Cleanup,
    Startup,
    Privacy,
    Updates,
    LargeFiles,
    Performance,
    Schedule,
    History,
    Settings,

    /// <summary>S-03~S-06 스캔 흐름. 메뉴 항목이 아니라 홈의 [스캔]으로만 들어간다.</summary>
    Scan,
}

/// <summary>왼쪽 내비게이션 항목. <see cref="Glyph"/>는 Segoe Fluent Icons 글리프(UI 문구 아님).</summary>
public sealed class NavigationItemViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly string _titleKey;

    public NavigationItemViewModel(LocalizationService localization, PageId page, string titleKey, string glyph)
    {
        _localization = localization;
        _titleKey = titleKey;
        Page = page;
        Glyph = glyph;
        _localization.PropertyChanged += OnLocalizationChanged;
    }

    public PageId Page { get; }

    public string Glyph { get; }

    public string Title => _localization[_titleKey];

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(nameof(Title));
}