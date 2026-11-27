using Npgsql;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>
/// The connection to the service's own Postgres database (<c>Database__*</c>, specs/002-identity
/// research R4). <c>Database__SslMode</c> defaults to <c>Require</c>, which RDS needs; Compose sets
/// <c>Disable</c> because the local Postgres has no certificate.
/// </summary>
public sealed class DatabaseOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "Database";

    /// <summary>The Postgres port used when <c>Database__Port</c> isn't set.</summary>
    public const int DefaultPort = 5432;

    /// <summary>The TLS mode used when <c>Database__SslMode</c> isn't set.</summary>
    public const string DefaultSslMode = nameof(Npgsql.SslMode.Require);

    #endregion

    #region Properties

    /// <summary>The database host name.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>The database port.</summary>
    public int Port { get; set; } = DefaultPort;

    /// <summary>The database name, one per service.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The service's database user.</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>The user's password, from a secret. Never logged.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>An Npgsql <see cref="Npgsql.SslMode"/> name, matched ignoring case.</summary>
    public string SslMode { get; set; } = DefaultSslMode;

    #endregion

    #region Public methods

    /// <summary>The Npgsql connection string for these settings.</summary>
    /// <returns>The connection string, which contains the password: never log it.</returns>
    public string ConnectionString() => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = Name,
        Username = Username,
        Password = Password,
        SslMode = Enum.Parse<Npgsql.SslMode>(SslMode, ignoreCase: true),
        // No Kerberos anywhere: without this, Npgsql probes GSS encryption first and the Alpine
        // image logs a missing libgssapi_krb5 on every new connection.
        GssEncryptionMode = GssEncryptionMode.Disable,
    }.ConnectionString;

    #endregion
}
