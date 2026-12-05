using System.Globalization;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Insight.Application.Abstractions;

namespace TeamPulse.Insight.Infrastructure.Stores;

/// <summary>
/// What both stores' queries share: one key condition read to the last page through
/// <see cref="DynamoStore{TMarker}.ReadAsync"/>, with store failures turned into
/// <see cref="AnalyticsStoreUnavailableException"/>, and the attribute readers.
/// </summary>
internal static class DynamoReads
{
    #region Public methods

    /// <summary>The key condition of a day range: <c>sk BETWEEN DAY#&lt;from&gt; AND DAY#&lt;to&gt;#~</c>, every type of every day.</summary>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <returns>The expression and its two sort-key values.</returns>
    public static (string Condition, string Low, string High) DayRange(DateOnly from, DateOnly to) =>
        ("pk = :pk AND sk BETWEEN :low AND :high", "DAY#" + Text(from), "DAY#" + Text(to) + "#~");

    /// <summary>Every item matching <paramref name="condition"/> in <paramref name="partition"/>, across pages.</summary>
    /// <typeparam name="TMarker">The store.</typeparam>
    /// <param name="store">The store.</param>
    /// <param name="partition">The <c>pk</c> value.</param>
    /// <param name="condition">The key condition, using <c>:pk</c> and the names in <paramref name="values"/>.</param>
    /// <param name="values">The condition's other values.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The items.</returns>
    /// <exception cref="AnalyticsStoreUnavailableException">The store couldn't be read.</exception>
    public static async Task<List<Dictionary<string, AttributeValue>>> QueryAllAsync<TMarker>(
        DynamoStore<TMarker> store,
        string partition,
        string condition,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancellationToken)
        where TMarker : class
    {
        var items = new List<Dictionary<string, AttributeValue>>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var attributeValues = new Dictionary<string, AttributeValue> { [":pk"] = new() { S = partition } };
            foreach (var (name, value) in values)
            {
                attributeValues[name] = new AttributeValue { S = value };
            }

            var request = new QueryRequest
            {
                TableName = store.TableName,
                KeyConditionExpression = condition,
                ExpressionAttributeValues = attributeValues,
                ExclusiveStartKey = startKey,
            };
            QueryResponse response;
            try
            {
                response = await store.ReadAsync((dynamo, ct) => dynamo.QueryAsync(request, ct), cancellationToken);
            }
            catch (DynamoStoreUnavailableException ex)
            {
                throw new AnalyticsStoreUnavailableException(ex.Kind, ex.InnerException);
            }

            items.AddRange(response.Items ?? []);
            startKey = response.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (startKey is not null);

        return items;
    }

    /// <summary>A UUID as the stores write it.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The lower-case text.</returns>
    public static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>A date as the stores write it.</summary>
    /// <param name="date">The date.</param>
    /// <returns><c>YYYY-MM-DD</c>.</returns>
    public static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A date attribute, or null when missing or invalid.</summary>
    /// <param name="value">The attribute's text.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>A non-negative number attribute, or 0 when missing or invalid.</summary>
    /// <param name="item">The item.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The number.</returns>
    public static int Number(Dictionary<string, AttributeValue> item, string name) =>
        item.TryGetValue(name, out var value) && int.TryParse(value.N, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? Math.Max(0, number)
            : 0;

    /// <summary>A string attribute, or null.</summary>
    /// <param name="item">The item.</param>
    /// <param name="name">The attribute.</param>
    /// <returns>The text, or null.</returns>
    public static string? String(Dictionary<string, AttributeValue> item, string name) =>
        item.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value.S) ? value.S : null;

    #endregion
}
