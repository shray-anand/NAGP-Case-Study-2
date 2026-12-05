using System.Text.Json;
using TeamPulse.Notification.Delivery;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>One entry the recording sink wrote.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Json">The JSON a real sink would have written.</param>
/// <param name="Document">The JSON, parsed.</param>
public sealed record RecordedEntry(NotificationEntry Entry, string Json, JsonElement Document);
