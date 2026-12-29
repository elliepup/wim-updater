using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace wim_updater.Themes;

/// <summary>
/// Visible when the value is true, non-null, or equal to the parameter. Use Invert to flip the result.
/// </summary>
public sealed class VisibleWhen : IValueConverter
{
    public bool Invert { get; init; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var matches = parameter is not null ? Equals(value, parameter) : value is bool flag ? flag : value is not null;
        return matches != Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
