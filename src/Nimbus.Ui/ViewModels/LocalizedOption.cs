using System.ComponentModel;
using Nimbus.Ui.Localization;

namespace Nimbus.Ui.ViewModels;

/// <summary>선택 목록 항목. 표시 문자열은 리소스 키로 조회하며 언어가 바뀌면 갱신된다.</summary>
public sealed class LocalizedOption<T> : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly string _resourceKey;

    public LocalizedOption(LocalizationService localization, string resourceKey, T value)
    {
        _localization = localization;
        _resourceKey = resourceKey;
        Value = value;
        _localization.PropertyChanged += OnLocalizationChanged;
    }

    public T Value { get; }

    public string DisplayName => _localization[_resourceKey];

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e) =>
        OnPropertyChanged(nameof(DisplayName));
}