namespace ProjectFree.IntegrationTests;

/// <summary>Creates an isolated temporary folder and removes it after the test.</summary>
public sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ProjectFreeIntegrationTests",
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
