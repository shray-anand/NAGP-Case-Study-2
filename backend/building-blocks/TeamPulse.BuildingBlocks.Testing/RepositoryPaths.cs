namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>Locates files in the repository from a test's working directory.</summary>
public static class RepositoryPaths
{
    private static readonly Lazy<string> RootPath = new(FindRoot);

    /// <summary>
    /// The repository root: the nearest folder upwards that holds <c>backend/TeamPulse.slnx</c>.
    /// Shared files such as <c>contracts/</c> live here.
    /// </summary>
    public static string Root => RootPath.Value;

    /// <summary>The <c>backend/</c> folder, which holds the solution.</summary>
    public static string Backend => Path.Combine(Root, "backend");

    /// <summary>Combines <paramref name="parts"/> onto the repository root.</summary>
    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "backend", "TeamPulse.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException(
            $"backend/TeamPulse.slnx was not found above {AppContext.BaseDirectory}.");
    }
}
