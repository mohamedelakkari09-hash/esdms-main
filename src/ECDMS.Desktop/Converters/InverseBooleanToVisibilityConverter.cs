using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ECDMS.Desktop.Converters;

/// <summary>
/// يحول قيمة منطقية إلى رؤية مقلوبة (True = Collapsed، False = Visible).
/// </summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool b)
        {
            return b ? Visibility.Collapsed : Visibility.Visible;
        }
        return Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}