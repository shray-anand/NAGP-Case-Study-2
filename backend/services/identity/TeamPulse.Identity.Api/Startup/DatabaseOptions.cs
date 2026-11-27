using Microsoft.Extensions.Options;
using Npgsql;

namespace TeamPulse.Identity.Startup;

/// <summary>
/// The connection to Identity's own database (data-model.md section 7 <c>Database__*</c>,
/// research R4). <c>Database__SslMode</c> defaults to <c>Require</c>, which RDS needs; Compose sets
/// <c>Disable</c> because the local Postgres has no certificate.
/// </summary>
/// <remarks>Moves to BuildingBlocks in slice 4, when the Habit service needs it too.</remarks>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public const int DefaultPort = 5432;
    public const string DefaultSslMode = nameof(Npgsql.SslMode.Require);

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = DefaultPort;

    public string Name { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string SslMode { get; set; } = DefaultSslMode;

    public static void Register(IServiceCollection services)
    {
        services.AddOptions<DatabaseOptions>().BindConfiguration(SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
    }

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
}

/// <summary>Names the failing setting and never its value.</summary>
public sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        Require(options.Host, "Database__Host", failures);
        Require(options.Name, "Database__Name", failures);
        Require(options.Username, "Database__Username", failures);
        Require(options.Password, "Database__Password", failures);

        if (options.Port is < 1 or > 65535)
        {
            failures.Add("Database__Port must be between 1 and 65535.");
        }

        if (!Enum.TryParse<SslMode>(options.SslMode, ignoreCase: true, out _) || int.TryParse(options.SslMode, out _))
        {
            failures.Add($"Database__SslMode must be one of {string.Join(", ", Enum.GetNames<SslMode>())}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Require(string value, string setting, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"{setting} is required.");
        }
    }
}
