namespace ProjectFree.Presentation.ViewModels;

/// <summary>Maps stable source keys from the detection module to localized resource keys.</summary>
internal static class SteamSourceText
{
    public static string ResourceKey(string? source)
    {
        return source switch
        {
            "registry" => "Steam_Source_Registry",
            "default_path" => "Steam_Source_DefaultPath",
            "environment" => "Steam_Source_Environment",
            "preferred" => "Steam_Source_Preferred",
            _ => "Steam_Source_Unknown"
        };
    }
}
