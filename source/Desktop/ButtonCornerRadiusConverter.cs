using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows;

namespace MROToolkit.Desktop;

public sealed class ButtonCornerRadiusConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double height = value is double number && double.IsFinite(number) ? Math.Max(0, number) : 0;
        return new CornerRadius(Math.Min(12, height * 0.22));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
