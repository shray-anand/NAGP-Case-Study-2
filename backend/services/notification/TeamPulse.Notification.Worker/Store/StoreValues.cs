using System.Globalization;
using Amazon.DynamoDBv2.Model;

namespace TeamPulse.Notification.Store;

/// <summary>
/// How the store writes keys, times and expiry (data-model.md sections 1 to 5). Times are fixed-width
/// ISO 8601 UTC with milliseconds, so a condition can compare them as strings (<c>leaseUntil &lt; :now</c>).
/// </summary>
internal static class StoreValues
{
    #region Constants and fields

    /// <summary>The partition key attribute.</summary>
    public const string PartitionKey = "pk";

    /// <summary>The sort key attribute.</summary>
    public const string SortKey = "sk";

    /// <summary>The TTL attribute, epoch seconds.</summary>
    public const string ExpiresAt = "expiresAt";

    /// <summary>How long a claim's lease lasts (research R7).</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    #endregion

    #region Public methods

    /// <summary>A string attribute.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The attribute value.</returns>
    public static AttributeValue S(string value) => new() { S = value };

    /// <summary>A number attribute.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The attribute value.</returns>
    public static AttributeValue N(long value) => new() { N = value.ToString(CultureInfo.InvariantCulture) };

    /// <summary>The key of one item.</summary>
    /// <param name="pk">The partition key.</param>
    /// <param name="sk">The sort key.</param>
    /// <returns>The key.</returns>
    public static Dictionary<string, AttributeValue> Key(string pk, string sk) =>
        new() { [PartitionKey] = S(pk), [SortKey] = S(sk) };

    /// <summary>A time as the store writes it: <c>yyyy-MM-ddTHH:mm:ss.fffZ</c>.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The text.</returns>
    public static string Time(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Epoch seconds of 00:00 UTC, <paramref name="days"/> after <paramref name="day"/>.</summary>
    /// <param name="day">The day.</param>
    /// <param name="days">Days to add.</param>
    /// <returns>The TTL value.</returns>
    public static long ExpiryAfter(DateOnly day, int days) =>
        new DateTimeOffset(day.AddDays(days).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeSeconds();

    /// <summary>A string attribute of an item, or null.</summary>
    /// <param name="item">The item, or null.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>Its string value, or null.</returns>
    public static string? Text(IReadOnlyDictionary<string, AttributeValue>? item, string name) =>
        item is not null && item.TryGetValue(name, out var value) ? value.S : null;

    /// <summary>A number attribute of an item, or null.</summary>
    /// <param name="item">The item, or null.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>Its value, or null.</returns>
    public static long? Number(IReadOnlyDictionary<string, AttributeValue>? item, string name) =>
        item is not null && item.TryGetValue(name, out var value) && value.N is { } n
            ? long.Parse(n, NumberStyles.Integer, CultureInfo.InvariantCulture)
            : null;

    #endregion
}
