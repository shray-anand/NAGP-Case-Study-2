namespace TeamPulse.BuildingBlocks.Http;

/// <summary>
/// The caller's address as seen at the public entry point (specs/002-identity research R7).
/// Entries on the right of <c>X-Forwarded-For</c> were appended by our own proxies, so a caller
/// can't forge them; the leftmost entry is whatever the caller sent.
/// </summary>
public static class ClientAddress
{
    #region Constants and fields

    /// <summary>Used when there is neither a forwarded entry nor a connection address.</summary>
    public const string Unknown = "unknown";

    /// <summary>The header our proxies append the caller's address to.</summary>
    public const string ForwardedForHeader = "X-Forwarded-For";

    #endregion

    #region Public methods

    /// <summary>
    /// The entry <paramref name="trustedHops"/> places from the right of
    /// <paramref name="xForwardedFor"/>; the leftmost one when there are fewer entries; the
    /// connection's <paramref name="remoteAddress"/> when there is no header.
    /// </summary>
    /// <param name="remoteAddress">The TCP peer address, which is the nearest proxy.</param>
    /// <param name="xForwardedFor">The raw <c>X-Forwarded-For</c> header, if any.</param>
    /// <param name="trustedHops">How many proxies in front of the service append to the header.</param>
    /// <returns>The client address, or <see cref="Unknown"/>.</returns>
    public static string Resolve(string? remoteAddress, string? xForwardedFor, int trustedHops)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(trustedHops, 1);
        var entries = (xForwardedFor ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length == 0)
        {
            return string.IsNullOrWhiteSpace(remoteAddress) ? Unknown : remoteAddress;
        }

        return entries.Length >= trustedHops ? entries[^trustedHops] : entries[0];
    }

    #endregion
}
