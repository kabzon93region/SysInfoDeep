namespace SysInfoDeep.Tests;

/// <summary>
/// Scratch folders for tests. They live under the test output directory (bin/), which is always
/// writable for the test host and is ignored by git.
/// </summary>
internal static class TestPaths
{
    public static string CreateTempDirectory()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "test-tmp");
        Directory.CreateDirectory(root);
        string directory = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    public static void Delete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover scratch folder is harmless and ignored by git.
        }
    }
}
