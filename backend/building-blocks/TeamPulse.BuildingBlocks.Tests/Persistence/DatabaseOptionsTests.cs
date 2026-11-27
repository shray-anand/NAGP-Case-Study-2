using Microsoft.Extensions.Configuration;
using Npgsql;
using TeamPulse.BuildingBlocks.Persistence;

namespace TeamPulse.BuildingBlocks.Tests.Persistence;

/// <summary>The <c>Database__*</c> settings (data-model.md section 7 <c>ConfigurationSetting</c>).</summary>
public sealed class DatabaseOptionsTests
{
    #region Constants and fields

    /// <summary>A recognisable password, so tests can prove it never appears in a failure message.</summary>
    private const string Password = "s3cret-Value-That-Must-Not-Leak";

    #endregion

    #region Tests

    /// <summary>The required settings alone pass validation, and the connection string defaults to port 5432 and SSL mode <c>Require</c>.</summary>
    [Fact]
    public void The_connection_string_uses_the_defaults_for_port_and_ssl_mode()
    {
        var options = Bind(Complete());

        Assert.True(new DatabaseOptionsValidator().Validate(null, options).Succeeded);
        var builder = new NpgsqlConnectionStringBuilder(options.ConnectionString());
        Assert.Equal("postgres", builder.Host);
        Assert.Equal(5432, builder.Port);
        Assert.Equal("identity", builder.Database);
        Assert.Equal("identity_svc", builder.Username);
        Assert.Equal(Password, builder.Password);
        Assert.Equal(SslMode.Require, builder.SslMode);
    }

    /// <summary>The optional <c>Database__Port</c> and <c>Database__SslMode</c> settings override the defaults.</summary>
    [Fact]
    public void Port_and_ssl_mode_can_be_set()
    {
        var settings = Complete();
        settings["Database:Port"] = "6543";
        settings["Database:SslMode"] = "Disable";

        var builder = new NpgsqlConnectionStringBuilder(Bind(settings).ConnectionString());

        Assert.Equal(6543, builder.Port);
        Assert.Equal(SslMode.Disable, builder.SslMode);
    }

    /// <summary>Each missing required setting fails validation, naming its environment variable and never the password.</summary>
    [Theory]
    [InlineData("Database:Host", "Database__Host")]
    [InlineData("Database:Name", "Database__Name")]
    [InlineData("Database:Username", "Database__Username")]
    [InlineData("Database:Password", "Database__Password")]
    public void A_missing_required_setting_fails_naming_it_without_values(string key, string settingName)
    {
        var settings = Complete();
        settings.Remove(key);

        var result = new DatabaseOptionsValidator().Validate(null, Bind(settings));

        Assert.True(result.Failed);
        Assert.Contains(settingName, result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, result.FailureMessage, StringComparison.Ordinal);
    }

    /// <summary>An unknown SSL mode or an out-of-range port fails validation, naming the setting and never the password.</summary>
    [Theory]
    [InlineData("Database:SslMode", "Sometimes", "Database__SslMode")]
    [InlineData("Database:Port", "0", "Database__Port")]
    [InlineData("Database:Port", "70000", "Database__Port")]
    public void An_invalid_optional_setting_fails_naming_it(string key, string value, string settingName)
    {
        var settings = Complete();
        settings[key] = value;

        var result = new DatabaseOptionsValidator().Validate(null, Bind(settings));

        Assert.True(result.Failed);
        Assert.Contains(settingName, result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, result.FailureMessage, StringComparison.Ordinal);
    }

    #endregion

    #region Private methods

    /// <summary>A fresh set of every required setting, which each test then breaks or extends.</summary>
    private static Dictionary<string, string?> Complete() => new()
    {
        ["Database:Host"] = "postgres",
        ["Database:Name"] = "identity",
        ["Database:Username"] = "identity_svc",
        ["Database:Password"] = Password,
    };

    /// <summary>Binds the settings to <see cref="DatabaseOptions"/> the way the host's configuration does.</summary>
    private static DatabaseOptions Bind(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var options = new DatabaseOptions();
        configuration.GetSection(DatabaseOptions.SectionName).Bind(options);
        return options;
    }

    #endregion
}
