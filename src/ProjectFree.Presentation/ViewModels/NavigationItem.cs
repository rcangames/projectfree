using System.Collections.ObjectModel;
using ProjectFree.Core.Abstractions.Localization;

namespace ProjectFree.Presentation.ViewModels;

/// <summary>One sidebar entry. Planned entries open an honest placeholder page.</summary>
public sealed class NavigationItem : ObservableObject
{
    private readonly ILocalizationService _localization;
    private bool _isSelected;

    public NavigationItem(
        string key,
        string navTitleKey,
        string pageTitleKey,
        string pageSubtitleKey,
        string iconGlyph,
        bool isPlanned,
        ILocalizationService localization)
    {
        Key = key;
        TitleKey = navTitleKey;
        PageTitleKey = pageTitleKey;
        PageSubtitleKey = pageSubtitleKey;
        IconGlyph = iconGlyph;
        IsPlanned = isPlanned;
        _localization = localization;
    }

    public string Key { get; }

    public string TitleKey { get; }

    public string PageTitleKey { get; }

    public string PageSubtitleKey { get; }

    public string IconGlyph { get; }

    public bool IsPlanned { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string Title => _localization[TitleKey];

    public string Subtitle => _localization[PageSubtitleKey];

    public string PlannedBadge => IsPlanned ? _localization["Shell_Badge_Planned"] : string.Empty;

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(PlannedBadge));
    }
}

/// <summary>A labelled group of sidebar entries.</summary>
public sealed class NavigationGroup : ObservableObject
{
    private readonly ILocalizationService _localization;

    public NavigationGroup(string labelKey, ILocalizationService localization, IEnumerable<NavigationItem> items)
    {
        LabelKey = labelKey;
        _localization = localization;
        Items = new ObservableCollection<NavigationItem>(items);
    }

    public string LabelKey { get; }

    public ObservableCollection<NavigationItem> Items { get; }

    public string Label => _localization[LabelKey];

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Label));
        foreach (var item in Items)
        {
            item.RefreshLocalization();
        }
    }
}
