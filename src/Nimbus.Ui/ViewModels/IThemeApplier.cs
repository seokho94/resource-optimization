namespace Nimbus.Ui.ViewModels;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>앱 테마를 실제로 적용하는 쪽(WPF Application). 뷰모델 테스트에서는 가짜로 대체한다.</summary>
public interface IThemeApplier
{
    void Apply(AppTheme theme);
}