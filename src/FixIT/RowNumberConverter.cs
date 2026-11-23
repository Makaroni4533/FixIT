using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FixIT;

// Индекс строки WPF начинается с нуля. Пользователю показываем нумерацию с единицы.
public sealed class RowNumberConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int index ? (index + 1).ToString(culture) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        DependencyProperty.UnsetValue;
}
