using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Tracking.Tests.Integration;

namespace TeamPulse.Tracking.Tests;

/// <summary>The shared platform behaviour and the Tracking contract: both operations are served (research R6).</summary>
public sealed class ConformanceTests(TrackingFactory factory)
    : ServiceConformanceTests<Program>(factory), IClassFixture<TrackingFactory>;
