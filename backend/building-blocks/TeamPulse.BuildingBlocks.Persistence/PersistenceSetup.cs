using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>Registers a service's own Postgres database (system design section 7, D18).</summary>
public static class PersistenceSetup
{
    #region Public methods

    /// <summary>
    /// Registers the validated <see cref="DatabaseOptions"/>, <typeparamref name="TContext"/> on
    /// Npgsql, the <see cref="DatabaseInitializer{TContext}"/> and the EF Core log filters. Register
    /// seeders with <see cref="AddDatabaseSeeder{TContext, TSeeder}"/>.
    /// </summary>
    /// <typeparam name="TContext">The service's database.</typeparam>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddTeamPulsePostgres<TContext>(this WebApplicationBuilder builder)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
        services.AddDbContext<TContext>((provider, options) =>
            options.UseNpgsql(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString()));

        // Registered before the web server starts, so the schema is ready before the first request.
        services.AddHostedService<DatabaseInitializer<TContext>>();

        // Keep the migration lines, drop per-command logs. Commands are parameterised, but their
        // failures are reported once as unhandled_exception or handled as a 409 by the service.
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Migrations", LogLevel.Information);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.None);
        return builder;
    }

    /// <summary>Registers a seeder that the initializer runs after migrating.</summary>
    /// <typeparam name="TContext">The database the seeder writes to.</typeparam>
    /// <typeparam name="TSeeder">The seeder, resolved in the initializer's scope.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddDatabaseSeeder<TContext, TSeeder>(this IServiceCollection services)
        where TContext : DbContext
        where TSeeder : class, IDatabaseSeeder<TContext>
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<IDatabaseSeeder<TContext>, TSeeder>();
    }

    #endregion
}
