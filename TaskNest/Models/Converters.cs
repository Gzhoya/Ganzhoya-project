using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace InPro.Models;

public class Converters
{
    public static readonly IValueConverter BoolToInverse = new BoolToInverseConverter();
    public static readonly IValueConverter BoolToVisible = new BoolToVisibleConverter();
}

internal class BoolToInverseConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int len) return len == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (value is bool b) return b ? Visibility.Collapsed : Visibility.Visible;
        return Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

internal class BoolToVisibleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int len) return len > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (value is bool b) return b ? Visibility.Visible : Visibility.Collapsed;
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
