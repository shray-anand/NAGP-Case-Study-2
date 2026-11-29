namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>One request <see cref="FakeHabitApi"/> received.</summary>
/// <param name="Path">The request path.</param>
/// <param name="Authorization">The <c>Authorization</c> header, as sent.</param>
/// <param name="CorrelationId">The <c>X-Correlation-ID</c> header, as sent.</param>
public sealed record FakeHabitRequest(string Path, string? Authorization, string? CorrelationId);
