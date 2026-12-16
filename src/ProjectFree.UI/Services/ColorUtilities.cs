using System.Globalization;
using System.Windows.Media;

namespace ProjectFree.UI.Services;

/// <summary>Color parsing and derived-color helpers used by the theme service.</summary>
public static class ColorUtilities
{
    public static bool TryParseHex(string? value, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var hex = value.Trim();
        if (hex.StartsWith('#'))
        {
            hex = hex[1..];
        }

        if (hex.Length != 6)
        {
            return false;
        }

        try
        {
            var red = byte.Parse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var green = byte.Parse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var blue = byte.Parse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            color = Color.FromRgb(red, green, blue);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static Color ParseHex(string value)
    {
        return TryParseHex(value, out var color)
            ? color
            : throw new FormatException($"'{value}' is not a #RRGGBB color.");
    }

    public static Color Blend(Color source, Color target, double amount)
    {
        var clamped = Math.Clamp(amount, 0d, 1d);
        return Color.FromRgb(
            (byte)Math.Round(source.R + ((target.R - source.R) * clamped)),
            (byte)Math.Round(source.G + ((target.G - source.G) * clamped)),
            (byte)Math.Round(source.B + ((target.B - source.B) * clamped)));
    }

    public static Color WithAlpha(Color color, byte alpha)
    {
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    public static Color GetContrastForeground(Color background)
    {
        var luminance = ((0.2126 * background.R) + (0.7152 * background.G) + (0.0722 * background.B)) / 255d;
        return luminance > 0.62
            ? Color.FromRgb(0x07, 0x11, 0x1F)
            : Colors.White;
    }

    public static SolidColorBrush ToFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
