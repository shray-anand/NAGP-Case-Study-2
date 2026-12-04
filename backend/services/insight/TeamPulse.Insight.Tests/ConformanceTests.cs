using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Insight.Tests.Integration;

namespace TeamPulse.Insight.Tests;

/// <summary>The shared platform behaviour and the Insight contract: both operations are served (research R6, tasks T024, T039).</summary>
public sealed class ConformanceTests(InsightFactory factory)
    : ServiceConformanceTests<Program>(factory), IClassFixture<InsightFactory>;
