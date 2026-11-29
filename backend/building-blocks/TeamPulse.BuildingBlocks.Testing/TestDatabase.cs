using System.Globalization;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// One test class's own database in the assembly's <see cref="PostgresContainerFixture"/>
/// (specs/003-habits-activity-logging research R15), with the <c>Database:*</c> settings a service
/// needs to use it.
/// </summary>
/// <param name="Server">The container that holds the database.</param>
/// <param name="Name">The database name.</param>
public sealed record TestDatabase(PostgresContainerFixture Server, string Name)
{
    #region Properties

    /// <summary>The service's <c>Database:*</c> settings for this database, without TLS.</summary>
    public IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Database:Host"] = Server.Host,
        ["Database:Port"] = Server.Port.ToString(CultureInfo.InvariantCulture),
        ["Database:Name"] = Name,
        ["Database:Username"] = Server.Username,
        ["Database:Password"] = Server.Password,
        ["Database:SslMode"] = "Disable",
    };

    /// <summary>A superuser connection string, for direct checks.</summary>
    public string ConnectionString => Server.ConnectionString(Name);

    #endregion

    #region Public methods

    /// <summary>Creates an empty database named <c>&lt;prefix&gt;_&lt;guid&gt;</c>.</summary>
    /// <param name="server">The assembly's container.</param>
    /// <param name="prefix">A lower-case name prefix, for example <c>habit</c>.</param>
    /// <returns>The new database.</returns>
    public static async Task<TestDatabase> CreateAsync(PostgresContainerFixture server, string prefix)
    {
        ArgumentNullException.ThrowIfNull(server);
        return new TestDatabase(server, await server.CreateDatabaseAsync(prefix, TestContext.Current.CancellationToken));
    }

    #endregion
}
