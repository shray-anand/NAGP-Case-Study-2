using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Notification.Tests;

/// <summary>The shared platform behaviour and, for a public API, its contract (research R6).</summary>
public sealed class ConformanceTests(TeamPulseFactory<Program> factory)
    : WorkerConformanceTests<Program>(factory), IClassFixture<TeamPulseFactory<Program>>;
