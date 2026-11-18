using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GameServerBlocker.App.Converters;

/// <summary>
/// Converts a boolean value to Visibility with optional inversion.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var boolValue = value is bool b && b;
        if (Invert)
        {
            boolValue = !boolValue;
        }

        return boolValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is Visibility visibility)
        {
            var isVisible = visibility == Visibility.Visible;
            return Invert ? !isVisible : isVisible;
        }

        return false;
    }
}
