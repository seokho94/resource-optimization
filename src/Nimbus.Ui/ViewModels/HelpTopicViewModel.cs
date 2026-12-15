using System.ComponentModel;
using System.Windows.Input;
using Nimbus.Ui.Localization;

namespace Nimbus.Ui.ViewModels;

/// <summary>F-27 '하지 않는 이유' 항목 식별자.</summary>
public enum HelpTopicId
{
    Registry,
    Memory,
    Prefetch,
    Tcp,
}

/// <summary>S-16 도움말 Expander 한 행: 한 줄 결론, 이유, 대체 기능 링크, 근거 자료.</summary>
public sealed class HelpTopicViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly string _keyPrefix;
    private bool _isExpanded;

    public HelpTopicViewModel(
        LocalizationService localization, HelpTopicId id, PageId alternativePage, string evidenceUrl,
        Action<PageId> navigate, Action<string> openLink)
    {
        _localization = localization;
        Id = id;
        _keyPrefix = $"Help_{id}_";
        AlternativePage = alternativePage;
        EvidenceUrl = evidenceUrl;
        OpenAlternativeCommand = new RelayCommand(() => navigate(AlternativePage));
        OpenEvidenceCommand = new RelayCommand(() => openLink(EvidenceUrl));
        _localization.PropertyChanged += OnLocalizationChanged;
    }

    public HelpTopicId Id { get; }

    /// <summary>'대신 이 제품이 하는 것' 링크가 이동할 페이지.</summary>
    public PageId AlternativePage { get; }

    public string EvidenceUrl { get; }

    public ICommand OpenAlternativeCommand { get; }

    public ICommand OpenEvidenceCommand { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public string Title => _localization[_keyPrefix + "Title"];

    public string Conclusion => _localization[_keyPrefix + "Conclusion"];

    public string Why => _localization[_keyPrefix + "Why"];

    public string Alternative => _localization[_keyPrefix + "Alt"];

    public string AlternativeButton => _localization[_keyPrefix + "AltButton"];

    public string EvidenceLabel => _localization["Help_EvidenceLabel"];

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(string.Empty);
}
