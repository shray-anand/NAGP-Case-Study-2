namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>The bus's answer for one <see cref="BusEntry"/>.</summary>
/// <param name="ErrorCode">The entry's error code, or null when the bus accepted it.</param>
public sealed record BusEntryResult(string? ErrorCode)
{
    #region Properties

    /// <summary>An accepted entry.</summary>
    public static BusEntryResult Accepted { get; } = new((string?)null);

    /// <summary>Whether the bus accepted the entry.</summary>
    public bool IsAccepted => ErrorCode is null;

    #endregion
}
