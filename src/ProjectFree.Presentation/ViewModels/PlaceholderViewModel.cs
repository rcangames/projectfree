using System.Collections.ObjectModel;
using ProjectFree.Core.Abstractions.Localization;

namespace ProjectFree.Presentation.ViewModels;

/// <summary>
/// Honest placeholder for a module that is planned but not built yet. It contains no controls
/// that pretend to perform work.
/// </summary>
public sealed class PlaceholderViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly string _phaseKey;
    private readonly string _descriptionKey;

    private PlaceholderViewModel(
        string phaseKey,
        string descriptionKey,
        IEnumerable<string> featureKeys,
        ILocalizationService localization)
    {
        _phaseKey = phaseKey;
        _descriptionKey = descriptionKey;
        _localization = localization;
        Features = new ObservableCollection<PlaceholderFeatureViewModel>(
            featureKeys.Select(key => new PlaceholderFeatureViewModel(key, localization)));
        _localization.LanguageChanged += (_, _) => RefreshLocalization();
    }

    public ObservableCollection<PlaceholderFeatureViewModel> Features { get; }

    public string Title => _localization["Placeholder_NotAvailable_Title"];

    public string Description => _localization[_descriptionKey];

    public string StatusBadge => _localization[_phaseKey];

    public string PlannedFeaturesTitle => _localization["Placeholder_PlannedFeatures"];

    public string CurrentStateNote => _localization["Placeholder_CurrentState"];

    public static PlaceholderViewModel? CreateFor(string navigationKey, ILocalizationService localization)
    {
        return navigationKey switch
        {
            "library" => new PlaceholderViewModel(
                "Placeholder_Status_Phase4",
                "Placeholder_Library_Desc",
                ["Placeholder_Library_F1", "Placeholder_Library_F2", "Placeholder_Library_F3", "Placeholder_Library_F4"],
                localization),
            "search" => new PlaceholderViewModel(
                "Placeholder_Status_Phase3",
                "Placeholder_Search_Desc",
                ["Placeholder_Search_F1", "Placeholder_Search_F2", "Placeholder_Search_F3", "Placeholder_Search_F4"],
                localization),
            "downloads" => new PlaceholderViewModel(
                "Placeholder_Status_Phase5",
                "Placeholder_Downloads_Desc",
                ["Placeholder_Downloads_F1", "Placeholder_Downloads_F2", "Placeholder_Downloads_F3", "Placeholder_Downloads_F4"],
                localization),
            "backups" => new PlaceholderViewModel(
                "Placeholder_Status_Phase6",
                "Placeholder_Backups_Desc",
                ["Placeholder_Backups_F1", "Placeholder_Backups_F2", "Placeholder_Backups_F3", "Placeholder_Backups_F4"],
                localization),
            "logs" => new PlaceholderViewModel(
                "Placeholder_Status_Phase8",
                "Placeholder_Logs_Desc",
                ["Placeholder_Logs_F1", "Placeholder_Logs_F2", "Placeholder_Logs_F3", "Placeholder_Logs_F4"],
                localization),
            _ => null
        };
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(StatusBadge));
        OnPropertyChanged(nameof(PlannedFeaturesTitle));
        OnPropertyChanged(nameof(CurrentStateNote));
        foreach (var feature in Features)
        {
            feature.RefreshLocalization();
        }
    }
}

public sealed class PlaceholderFeatureViewModel : ObservableObject
{
    private readonly ILocalizationService _localization;
    private readonly string _textKey;

    public PlaceholderFeatureViewModel(string textKey, ILocalizationService localization)
    {
        _textKey = textKey;
        _localization = localization;
    }

    public string Text => _localization[_textKey];

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Text));
    }
}
