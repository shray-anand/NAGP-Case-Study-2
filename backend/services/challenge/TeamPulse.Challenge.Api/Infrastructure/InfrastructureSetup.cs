using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Enrollments;
using TeamPulse.Challenges.Infrastructure.Persistence;
using TeamPulse.Challenges.Infrastructure.Progress;
using TeamPulse.Challenges.Infrastructure.Queries;
using TeamPulse.Challenges.Infrastructure.Repositories;

namespace TeamPulse.Challenges.Infrastructure;

/// <summary>Registers the Challenge service's database, outbox and the adapters behind its domain and application interfaces.</summary>
public static class InfrastructureSetup
{
    #region Public methods

    /// <summary>
    /// Registers the Postgres database (the validated <c>Database__*</c> settings, migrations at
    /// startup), the transactional outbox and its publisher (<c>Events__*</c>, <c>Outbox__*</c>), and
    /// the repositories, read-side queries and unit of work (all scoped). Also the progress store,
    /// read-only, from the validated <c>Progress__*</c> settings (D23, D24) and its queries.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddChallengeInfrastructure(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddTeamPulsePostgres<ChallengeDbContext>();
        builder.AddTeamPulseOutbox<ChallengeDbContext>();
        var services = builder.Services;
        services.AddScoped<IChallengeRepository, ChallengeRepository>();
        services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
        services.AddScoped<IChallengeQueries, ChallengeQueries>();
        services.AddScoped<IChallengeUnitOfWork, ChallengeUnitOfWork>();

        // The progress store, read-only: challenge-processor alone writes it (research R5, R13).
        services.AddTeamPulseDynamoStore<ProgressStore>(ProgressStore.SectionName, ProgressStore.DefaultTableName);
        services.AddScoped<IProgressQueries, DynamoProgressQueries>();
        return builder;
    }

    #endregion
}
