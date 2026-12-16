namespace ProjectFree.SecurityTests;

/// <summary>Creates an isolated temporary folder and removes it after the test.</summary>
public sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ProjectFreeSecurityTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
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
