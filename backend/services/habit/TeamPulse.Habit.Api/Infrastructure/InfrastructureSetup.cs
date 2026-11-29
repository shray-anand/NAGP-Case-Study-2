using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Domain.Habits;
using TeamPulse.Habits.Infrastructure.Persistence;
using TeamPulse.Habits.Infrastructure.Queries;
using TeamPulse.Habits.Infrastructure.Repositories;

namespace TeamPulse.Habits.Infrastructure;

/// <summary>Registers the Habit service's database, outbox and the adapters behind the domain and application interfaces.</summary>
public static class InfrastructureSetup
{
    #region Public methods

    /// <summary>
    /// Registers the Postgres database (the validated <c>Database__*</c> settings, migrations at
    /// startup), the transactional outbox and its publisher (<c>Events__*</c>, <c>Outbox__*</c>), and
    /// the repository, read-side queries and unit of work (all scoped).
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddHabitInfrastructure(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddTeamPulsePostgres<HabitDbContext>();
        builder.AddTeamPulseOutbox<HabitDbContext>();
        var services = builder.Services;
        services.AddScoped<IHabitRepository, HabitRepository>();
        services.AddScoped<IHabitQueries, HabitQueries>();
        services.AddScoped<IHabitUnitOfWork, HabitUnitOfWork>();
        return builder;
    }

    #endregion
}
