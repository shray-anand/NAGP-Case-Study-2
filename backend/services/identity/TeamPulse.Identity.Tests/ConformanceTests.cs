using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Identity.Tests.Integration;

namespace TeamPulse.Identity.Tests;

/// <summary>The shared platform behaviour and, for a public API, its contract (research R6).</summary>
public sealed class ConformanceTests(IdentityFactory factory)
    : ServiceConformanceTests<Program>(factory), IClassFixture<IdentityFactory>;
