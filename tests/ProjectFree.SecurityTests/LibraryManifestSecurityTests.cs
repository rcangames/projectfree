using ProjectFree.Library.Manifests;

namespace ProjectFree.SecurityTests;

/// <summary>An appmanifest file is untrusted input. Its install folder must stay inside the library.</summary>
public sealed class LibraryManifestSecurityTests
{
    [Theory]
    [InlineData(@"..\Windows")]
    [InlineData("../../../etc")]
    [InlineData("folder/subfolder")]
    [InlineData(@"Nested\Folder")]
    [InlineData(@"D:\Absolute")]
    [InlineData("..")]
    [InlineData(".")]
    public void AppManifestParser_RejectsInstallDirectoryTraversal(string installDirectory)
    {
        var content = $$"""
            "AppState"
            {
                "appid"      "440"
                "name"       "Test Game"
                "installdir" "{{installDirectory.Replace("\\", "\\\\")}}"
                "StateFlags" "4"
            }
            """;

        var parsed = AppManifestParser.TryParse(content, 440, @"C:\Steam", out var game, out _);

        Assert.False(parsed);
        Assert.Null(game);
    }

    [Fact]
    public void AppManifestParser_RejectsNullAndControlCharactersInInstallDirectory()
    {
        var content = "\"AppState\" { \"appid\" \"440\" \"name\" \"Game\" \"installdir\" \"Game\0Dir\" }";

        Assert.False(AppManifestParser.TryParse(content, 440, @"C:\Steam", out _, out _));
    }
}
