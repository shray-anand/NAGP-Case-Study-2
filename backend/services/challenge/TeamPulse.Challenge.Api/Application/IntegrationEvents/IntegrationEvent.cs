namespace TeamPulse.Challenges.Application.IntegrationEvents;

/// <summary>An integration event ready for the outbox: its detail type, schema version and <c>data</c>.</summary>
/// <param name="DetailType">The EventBridge <c>DetailType</c>, for example <c>ChallengeJoined</c>.</param>
/// <param name="SchemaVersion">The version of the <c>data</c> schema.</param>
/// <param name="Data">The <c>data</c> record.</param>
public sealed record IntegrationEvent(string DetailType, int SchemaVersion, object Data);
