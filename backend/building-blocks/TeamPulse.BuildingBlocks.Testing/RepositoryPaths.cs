namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>Locates files in the repository from a test's working directory.</summary>
public static class RepositoryPaths
{
    #region Constants and fields

    /// <summary>The repository root, searched for once on first use.</summary>
    private static readonly Lazy<string> RootPath = new(FindRoot);

    #endregion

    #region Properties

    /// <summary>
    /// The repository root: the nearest folder upwards that holds <c>backend/TeamPulse.slnx</c>.
    /// Shared files such as <c>contracts/</c> live here.
    /// </summary>
    /// <exception cref="InvalidOperationException">No folder above the test's output holds <c>backend/TeamPulse.slnx</c>.</exception>
    public static string Root => RootPath.Value;

    /// <summary>The <c>backend/</c> folder, which holds the solution.</summary>
    public static string Backend => Path.Combine(Root, "backend");

    #endregion

    #region Public methods

    /// <summary>Combines <paramref name="parts"/> onto the repository root.</summary>
    /// <param name="parts">The path segments below the root, for example <c>"contracts", "openapi", "identity.yaml"</c>.</param>
    /// <returns>The full path.</returns>
    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    #endregion

    #region Private methods

    /// <summary>Walks up from the test's output folder to the first folder that holds <c>backend/TeamPulse.slnx</c>.</summary>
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

    #endregion
}
