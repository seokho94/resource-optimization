using System.Windows;
using Nimbus.Ui.ViewModels;

namespace Nimbus.Ui.Services;

/// <summary>.NET 10 WPF 내장 Fluent 테마(<see cref="ThemeMode"/>)를 적용한다.</summary>
public sealed class WpfThemeApplier : IThemeApplier
{
    public void Apply(AppTheme theme)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }
        var mode = theme switch
        {
            AppTheme.Light => ThemeMode.Light,
            AppTheme.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
        application.ThemeMode = mode;
        foreach (Window window in application.Windows)
        {
            window.ThemeMode = mode;
        }
    }
}