using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MROToolkit.Desktop;

public sealed class GpuModeIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string key = value?.ToString() switch
        {
            "0" => "GpuModeIntegratedIcon",
            "1" => "GpuModeHybridIcon",
            "2" => "GpuModeDedicatedIcon",
            _ => "GpuModeCardIcon"
        };
        return Application.Current.Resources[key];
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
