using System.Windows.Data;
using System.Windows.Markup;
using ProjectFree.Core.Localization;

namespace ProjectFree.UI.Localization;

/// <summary>
/// XAML markup extension for static resource keys:
/// <c>Text="{loc:Loc Dashboard_Hero_Title}"</c>. It binds to the localization indexer, so
/// the text changes immediately when the language changes. Dynamic text that already comes
/// from a view-model property is bound normally.
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension : MarkupExtension
{
    public LocExtension()
    {
    }

    public LocExtension(string key)
    {
        Key = key;
    }

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]")
        {
            Source = LocalizationService.Current,
            Mode = BindingMode.OneWay
        };

        return binding.ProvideValue(serviceProvider);
    }
}
