using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ECDMS.Domain.Enums;

namespace ECDMS.Desktop.Converters;

/// <summary>
/// يحول <see cref="SeverityLevel"/> إلى فرشاة لون مميزة — يدعم التفرقة البصرية
/// بجانب النص (متطلب 8: لا اعتماد على اللون وحده).
/// </summary>
public sealed class SeverityToColorConverter : IValueConverter
{
    private static readonly SolidColorBrush LowBrush = new(Color.FromRgb(0x1E, 0x7B, 0x34));       // أخضر
    private static readonly SolidColorBrush MediumBrush = new(Color.FromRgb(0xA1, 0x5C, 0x00));    // برتقالي/ذهبي
    private static readonly SolidColorBrush HighBrush = new(Color.FromRgb(0xB3, 0x26, 0x1E));      // أحمر
    private static readonly SolidColorBrush CriticalBrush = new(Color.FromRgb(0x7B, 0x1A, 0x7B));  // بنفسجي داكن
    private static readonly SolidColorBrush DefaultBrush = new(Color.FromRgb(0x4E, 0x5F, 0x70));   // رمادي افتراضي

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is SeverityLevel severity)
        {
            return severity switch
            {
                SeverityLevel.Low => LowBrush,
                SeverityLevel.Medium => MediumBrush,
                SeverityLevel.High => HighBrush,
                SeverityLevel.Critical => CriticalBrush,
                _ => DefaultBrush,
            };
        }
        return DefaultBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}