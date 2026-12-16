using System.Reflection;

namespace ProjectFree.Presentation.ViewModels;

/// <summary>Reads the product version from assembly metadata.</summary>
public sealed class AboutViewModel
{
    public AboutViewModel()
    {
        var assembly = typeof(AboutViewModel).Assembly;
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            var metadataSeparator = informationalVersion.IndexOf('+');
            Version = metadataSeparator >= 0 ? informationalVersion[..metadataSeparator] : informationalVersion;
        }
        else
        {
            Version = assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        }
    }

    public string Version { get; }
}
