using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Challenges.Tests.Integration;

namespace TeamPulse.Challenges.Tests;

/// <summary>The shared platform behaviour and the Challenge contract: all eight operations are served (research R4, R6).</summary>
public sealed class ConformanceTests(ChallengeFactory factory)
    : ServiceConformanceTests<Program>(factory), IClassFixture<ChallengeFactory>;
