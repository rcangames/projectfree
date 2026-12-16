using ProjectFree.Domain.Preferences;

namespace ProjectFree.Presentation.Services;

/// <summary>Applies a visual theme. Implemented by the WPF layer; view models only depend on this abstraction.</summary>
public interface IThemeService
{
    void Apply(AppTheme theme, string accentColorHex);
}
