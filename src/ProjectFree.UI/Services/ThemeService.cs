using System.Windows;
using System.Windows.Media;
using ProjectFree.Domain.Preferences;
using ProjectFree.Presentation.Services;

namespace ProjectFree.UI.Services;

/// <summary>
/// Swaps the palette resource dictionary and derives accent brushes from one color.
/// All styles reference these resources through DynamicResource, so one call updates
/// the whole visual tree.
/// </summary>
public sealed class ThemeService : IThemeService
{
    public void Apply(AppTheme theme, string accentColorHex)
    {
        var application = Application.Current
            ?? throw new InvalidOperationException("A WPF application must exist before a theme can be applied.");

        var resources = application.Resources;
        var palette = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/ProjectFree.UI;component/Themes/Palette.{theme}.xaml",
                UriKind.Absolute)
        };

        var existingIndex = -1;
        for (var index = 0; index < resources.MergedDictionaries.Count; index++)
        {
            var source = resources.MergedDictionaries[index].Source?.OriginalString;
            if (source is not null && source.Contains("Palette.", StringComparison.OrdinalIgnoreCase))
            {
                existingIndex = index;
                break;
            }
        }

        if (existingIndex >= 0)
        {
            resources.MergedDictionaries[existingIndex] = palette;
        }
        else
        {
            resources.MergedDictionaries.Insert(0, palette);
        }

        if (!ColorUtilities.TryParseHex(accentColorHex, out var accent))
        {
            accent = theme == AppTheme.Dark
                ? ColorUtilities.ParseHex(UserPreferences.DefaultDarkAccent)
                : ColorUtilities.ParseHex(UserPreferences.DefaultLightAccent);
        }

        var softAlpha = theme == AppTheme.Dark ? (byte)0x2E : (byte)0x1F;
        var borderAlpha = theme == AppTheme.Dark ? (byte)0x7A : (byte)0x66;

        SetBrush(resources, "AccentBrush", accent);
        SetBrush(resources, "AccentHoverBrush", ColorUtilities.Blend(accent, Colors.White, 0.16));
        SetBrush(resources, "AccentPressedBrush", ColorUtilities.Blend(accent, Colors.Black, 0.16));
        SetBrush(resources, "AccentForegroundBrush", ColorUtilities.GetContrastForeground(accent));
        SetBrush(resources, "AccentSoftBrush", ColorUtilities.WithAlpha(accent, softAlpha));
        SetBrush(resources, "AccentBorderBrush", ColorUtilities.WithAlpha(accent, borderAlpha));
    }

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        resources[key] = ColorUtilities.ToFrozenBrush(color);
    }
}
