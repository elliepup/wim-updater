using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace wim_updater.Themes;

/// <summary>
/// Visible when the value is true, non-null, non-zero, or equal to the parameter. Use Invert to flip the result.
/// </summary>
public sealed class VisibleWhen : IValueConverter
{
    public bool Invert { get; init; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var matches = parameter is not null ? Equals(value, parameter) : value switch
        {
            bool flag => flag,
            int count => count != 0,
            _ => value is not null
        };
        return matches != Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
