using Microsoft.Extensions.Logging.Abstractions;
using ProjectFree.Steam.Libraries;
using ProjectFree.Steam.Vdf;

namespace ProjectFree.UnitTests;

public sealed class VdfParserTests
{
    [Fact]
    public void Parse_ReadsNestedBlocksQuotedValuesUnquotedValuesAndComments()
    {
        const string vdf = """
            // leading comment
            "root"
            {
                "quoted"      "hello \"world\""
                unquoted      value
                "nested"
                {
                    "path"    "D:\\SteamLibrary"
                    "empty"   { }
                    "escaped" "line\nbreak"
                }
            }
            """;

        var roots = VdfParser.Parse(vdf);

        var root = Assert.Single(roots);
        Assert.Equal("root", root.Key);
        Assert.True(root.IsObject);
        Assert.Equal(3, root.Children!.Count);
        Assert.Equal("hello \"world\"", root.Children[0].Value);
        Assert.Equal("value", root.Children[1].Value);

        var nested = root.Children[2];
        Assert.Equal("nested", nested.Key);
        Assert.Equal(@"D:\SteamLibrary", nested.Children![0].Value);
        var empty = nested.Children[1];
        Assert.True(empty.IsObject);
        Assert.Empty(empty.Children!);
        Assert.Equal("line\nbreak", nested.Children[2].Value);
    }

    [Fact]
    public void Parse_EmptyInput_ReturnsNoNodes()
    {
        Assert.Empty(VdfParser.Parse("   \n // only a comment"));
    }

    [Fact]
    public void Parse_UnquotedKeysAndValues_AreSupported()
    {
        var roots = VdfParser.Parse("AppState { appid 440 name \"Team Fortress 2\" }");

        var state = Assert.Single(roots);
        Assert.Equal("AppState", state.Key);
        Assert.Equal("appid", state.Children![0].Key);
        Assert.Equal("440", state.Children[0].Value);
        Assert.Equal("name", state.Children[1].Key);
        Assert.Equal("Team Fortress 2", state.Children[1].Value);
    }

    [Fact]
    public void Parse_UnterminatedQuotedString_ThrowsWithLineNumber()
    {
        var exception = Assert.Throws<VdfParseException>(() => VdfParser.Parse("\"root\"\n\"broken"));
        Assert.Equal(2, exception.Line);
    }

    [Fact]
    public void Parse_QuotedStringWithLiteralNewline_IsRejected()
    {
        Assert.Throws<VdfParseException>(() => VdfParser.Parse("\"root\" \"line1\nline2\""));
    }

    [Fact]
    public void Parse_MissingValue_IsRejected()
    {
        Assert.Throws<VdfParseException>(() => VdfParser.Parse("\"root\" { \"key\" }"));
    }

    [Fact]
    public void Parse_UnclosedBlock_IsRejected()
    {
        Assert.Throws<VdfParseException>(() => VdfParser.Parse("\"root\" { \"key\" \"value\""));
    }

    [Fact]
    public void Parse_BlockNestingBeyondLimit_IsRejected()
    {
        const int depth = VdfParser.MaxNestingDepth + 2;
        var text = string.Concat(Enumerable.Repeat("\"k\" { ", depth))
            + "\"leaf\" \"v\""
            + string.Concat(Enumerable.Repeat(" }", depth));

        Assert.Throws<VdfParseException>(() => VdfParser.Parse(text));
    }

    [Fact]
    public void Parse_InputLargerThanLimit_IsRejected()
    {
        var oversized = new string('a', VdfParser.MaxInputCharacters + 1);
        Assert.Throws<VdfParseException>(() => VdfParser.Parse(oversized));
    }
}

public sealed class LibraryFoldersParserTests
{
    [Fact]
    public void Parse_CurrentFormat_ReturnsNormalizedPathsAndAppCounts()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"      "C:\\Program Files (x86)\\Steam"
                    "label"     ""
                    "apps"
                    {
                        "228980"    "Steamworks Common Redistributables"
                    }
                }
                "1"
                {
                    "path"      "D:\\SteamLibrary"
                    "apps"
                    {
                        "440"       "Team Fortress 2"
                        "620"       "Portal 2"
                    }
                }
            }
            """;

        var entries = LibraryFoldersParser.Parse(vdf);

        Assert.Equal(2, entries.Count);
        Assert.Equal(@"C:\Program Files (x86)\Steam", entries[0].Path);
        Assert.Equal(1, entries[0].ListedAppCount);
        Assert.Equal(@"D:\SteamLibrary", entries[1].Path);
        Assert.Equal(2, entries[1].ListedAppCount);
    }

    [Fact]
    public void Parse_LegacyFormat_ReturnsPaths()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"     "C:\\Steam"
                "1"     "D:/Games/SteamLibrary"
            }
            """;

        var entries = LibraryFoldersParser.Parse(vdf);

        Assert.Equal(2, entries.Count);
        Assert.Equal(@"C:\Steam", entries[0].Path);
        Assert.Equal(@"D:\Games\SteamLibrary", entries[1].Path);
        Assert.Equal(0, entries[0].ListedAppCount);
    }

    [Fact]
    public void Parse_InvalidRelativeAndTraversalPaths_AreSkipped()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "..\\outside" }
                "1" { "path" "relative\\library" }
                "2" { "path" "C:\\SteamLibrary\\..\\..\\Windows" }
                "3" { "path" "   " }
                "4" { "path" "E:\\Valid Library" }
                "5" { "label" "no path here" }
            }
            """;

        var entries = LibraryFoldersParser.Parse(vdf);

        var entry = Assert.Single(entries);
        Assert.Equal(@"E:\Valid Library", entry.Path);
    }

    [Fact]
    public void Parse_DuplicatePathsWithDifferentCasing_AreCollapsed()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "D:\\SteamLibrary" "apps" { "10" "A" } }
                "1" { "path" "d:\\steamlibrary" "apps" { "20" "B" } }
            }
            """;

        var entry = Assert.Single(LibraryFoldersParser.Parse(vdf));
        Assert.Equal(1, entry.ListedAppCount);
    }

    [Fact]
    public void Parse_MoreThanTheLimitOfLibraries_IsCapped()
    {
        var builder = new System.Text.StringBuilder("\"libraryfolders\" {");
        for (var index = 0; index < LibraryFoldersParser.MaxLibraries + 5; index++)
        {
            builder.Append(" \"k").Append(index).Append("\" { \"path\" \"D:\\\\Lib").Append(index).Append("\" }");
        }

        builder.Append(" }");

        var entries = LibraryFoldersParser.Parse(builder.ToString());
        Assert.Equal(LibraryFoldersParser.MaxLibraries, entries.Count);
    }

    [Fact]
    public void Parse_DocumentWithoutLibraryFoldersRoot_ReturnsEmpty()
    {
        Assert.Empty(LibraryFoldersParser.Parse("\"other\" { \"path\" \"D:\\\\Steam\" }"));
    }
}

public sealed class SteamLibraryReaderTests
{
    [Fact]
    public async Task ReadLibrariesAsync_IncludesInstallFolderAndValidatesVdfEntries()
    {
        using var temp = new TestDirectory();
        var install = temp.CreateDirectory("Steam");
        var secondLibrary = temp.CreateDirectory("Library2");
        var missingLibrary = Path.Combine(temp.Path, "MissingLibrary");
        Directory.CreateDirectory(Path.Combine(install, "steamapps"));
        Directory.CreateDirectory(Path.Combine(secondLibrary, "steamapps"));

        var vdf = $$"""
            "libraryfolders"
            {
                "0" { "path" "{{Escape(install)}}" "apps" { "10" "A" "20" "B" } }
                "1" { "path" "{{Escape(secondLibrary)}}" "apps" { "30" "C" } }
                "2" { "path" "{{Escape(missingLibrary)}}" }
                "3" { "path" "../outside" }
            }
            """;
        File.WriteAllText(Path.Combine(install, "steamapps", "libraryfolders.vdf"), vdf);

        var reader = new SteamLibraryReader(NullLogger<SteamLibraryReader>.Instance);
        var libraries = await reader.ReadLibrariesAsync(install + Path.DirectorySeparatorChar);

        Assert.Equal(3, libraries.Count);
        Assert.Equal(Path.GetFullPath(install), libraries[0].Path);
        Assert.True(libraries[0].IsAccessible);
        Assert.Equal(2, libraries[0].ListedAppCount);
        Assert.Equal(Path.GetFullPath(secondLibrary), libraries[1].Path);
        Assert.True(libraries[1].IsAccessible);
        Assert.Equal(1, libraries[1].ListedAppCount);
        Assert.Equal(Path.GetFullPath(missingLibrary), libraries[2].Path);
        Assert.False(libraries[2].IsAccessible);
    }

    [Fact]
    public async Task ReadLibrariesAsync_MalformedVdf_FallsBackToInstallFolder()
    {
        using var temp = new TestDirectory();
        var install = temp.CreateDirectory("Steam");
        Directory.CreateDirectory(Path.Combine(install, "steamapps"));
        File.WriteAllText(
            Path.Combine(install, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\" { \"0\" { \"path\" \"unterminated } }");

        var reader = new SteamLibraryReader(NullLogger<SteamLibraryReader>.Instance);
        var libraries = await reader.ReadLibrariesAsync(install);

        var entry = Assert.Single(libraries);
        Assert.Equal(Path.GetFullPath(install), entry.Path);
        Assert.True(entry.IsAccessible);
    }

    [Fact]
    public async Task ReadLibrariesAsync_MissingVdf_ReturnsInstallFolder()
    {
        using var temp = new TestDirectory();
        var install = temp.CreateDirectory("Steam");
        Directory.CreateDirectory(Path.Combine(install, "steamapps"));

        var reader = new SteamLibraryReader(NullLogger<SteamLibraryReader>.Instance);
        var libraries = await reader.ReadLibrariesAsync(install);

        var entry = Assert.Single(libraries);
        Assert.True(entry.IsAccessible);
        Assert.Equal(0, entry.ListedAppCount);
    }

    private static string Escape(string path)
    {
        return path.Replace("\\", "/", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
    }
}
