using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ProjectFree.UI.Services;

namespace ProjectFree.UI.Converters;

/// <summary>Converts a #RRGGBB string into a frozen WPF brush for accent swatches.</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is string hex && ColorUtilities.TryParseHex(hex, out var color)
            ? ColorUtilities.ToFrozenBrush(color)
            : Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
