using System.Globalization;
using System.Windows.Data;

namespace Nimbus.Ui.Views;

/// <summary>'보내지 않음' 라디오를 동의 값(bool)의 반대에 묶는다.</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
