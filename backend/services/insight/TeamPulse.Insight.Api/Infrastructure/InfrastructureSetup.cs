using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Insight.Application.Abstractions;
using TeamPulse.Insight.Infrastructure.Stores;

namespace TeamPulse.Insight.Infrastructure;

/// <summary>Registers the Insight service's two stores and the queries behind its application ports.</summary>
public static class InfrastructureSetup
{
    #region Public methods

    /// <summary>
    /// Registers <c>insight-user-daily</c> and <c>insight-team-daily</c>, read-only, from the validated
    /// <c>UserDaily__*</c> and <c>TeamDaily__*</c> settings (data-model.md section 13, D24), and their
    /// queries (scoped). Insight owns no relational database: <c>analytics-aggregator</c> alone writes
    /// both stores (research R2, R3).
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddInsightInfrastructure(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        services.AddTeamPulseDynamoStore<UserDailyStore>(UserDailyStore.SectionName, UserDailyStore.DefaultTableName);
        services.AddTeamPulseDynamoStore<TeamDailyStore>(TeamDailyStore.SectionName, TeamDailyStore.DefaultTableName);
        services.AddScoped<IMemberAnalyticsQueries, DynamoMemberAnalyticsQueries>();
        services.AddScoped<ITeamAnalyticsQueries, DynamoTeamAnalyticsQueries>();
        return builder;
    }

    #endregion
}
