namespace ProjectFree.UnitTests;

/// <summary>Creates an isolated temporary folder and removes it after the test.</summary>
public sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ProjectFreeTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string CreateDirectory(params string[] parts)
    {
        var result = System.IO.Path.Combine([Path, .. parts]);
        Directory.CreateDirectory(result);
        return result;
    }

    public string WriteFile(string relativePath, string content)
    {
        var result = System.IO.Path.Combine(Path, relativePath);
        var directory = System.IO.Path.GetDirectoryName(result);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(result, content);
        return result;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup for temporary test data.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup for temporary test data.
        }
    }
}
