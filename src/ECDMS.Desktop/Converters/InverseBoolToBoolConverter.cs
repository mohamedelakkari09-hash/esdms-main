using System;
using System.Globalization;
using System.Windows.Data;

namespace ECDMS.Desktop.Converters;

/// <summary>
/// يحول قيمة منطقية إلى قيمة منطقية مقلوبة (True → False، False → True).
/// تُستخدم لتعطيل الأزرار أثناء IsBusy دون الاعتماد على خاصية IsNotBusy
/// التي توجد فقط في الـ ViewModels المشتقة من BaseViewModel.
/// </summary>
public sealed class InverseBoolToBoolConverter : IValueConverter
{
    public static readonly InverseBoolToBoolConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}