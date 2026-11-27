namespace TeamPulse.Identity.Tests.Integration;

/// <summary>Runs alone, so other test classes' hashing doesn't skew the timings.</summary>
[CollectionDefinition(nameof(TimingCollection), DisableParallelization = true)]
public sealed class TimingCollection;
