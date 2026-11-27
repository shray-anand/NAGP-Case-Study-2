namespace TeamPulse.Identity.Security;

/// <summary>
/// The caller's address as seen at the public entry point (research R7), for the sign-in throttle
/// only. Entries on the right of <c>X-Forwarded-For</c> were appended by our own proxies, so a
/// caller can't forge them; the leftmost entry is whatever the caller sent.
/// </summary>
public static class ClientAddress
{
    /// <summary>Used when there is neither a forwarded entry nor a connection address.</summary>
    public const string Unknown = "unknown";

    /// <summary>
    /// The entry <paramref name="trustedHops"/> places from the right of
    /// <paramref name="xForwardedFor"/>; the leftmost one when there are fewer entries; the
    /// connection's <paramref name="remoteAddress"/> when there is no header.
    /// </summary>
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
}
