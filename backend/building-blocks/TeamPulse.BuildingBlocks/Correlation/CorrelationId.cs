using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace TeamPulse.BuildingBlocks.Correlation;

/// <summary>
/// The correlation ID rule (data-model.md section 2 <c>CorrelationContext.correlationId</c>): an
/// inbound <c>X-Correlation-ID</c> is kept when it matches <c>^[A-Za-z0-9._-]{1,64}$</c>,
/// otherwise a new 32-character lowercase hex value is used. The gateway applies the same rule.
/// </summary>
public static partial class CorrelationId
{
    #region Constants and fields

    /// <summary>The header the ID travels in, inbound, outbound and on every response.</summary>
    public const string HeaderName = "X-Correlation-ID";

    /// <summary>The logging scope key. Loki queries depend on this exact name.</summary>
    public const string LogScopeKey = "correlationId";

    /// <summary>The tag set on the request's trace span.</summary>
    public const string ActivityTagName = "correlation.id";

    /// <summary>The private key the ID is stored under in <see cref="HttpContext.Items"/>.</summary>
    private static readonly object ItemKey = new();

    /// <summary>The ID of the request on the current async flow, read by outgoing calls.</summary>
    private static readonly AsyncLocal<string?> CurrentValue = new();

    #endregion

    #region Properties

    /// <summary>The correlation ID of the request being processed on this async flow, if any.</summary>
    public static string? Current => CurrentValue.Value;

    #endregion

    #region Public methods

    /// <summary>Whether an inbound ID may be kept, so a caller can't inject arbitrary text into logs.</summary>
    /// <param name="value">The inbound header value.</param>
    /// <returns>True when the value matches <c>^[A-Za-z0-9._-]{1,64}$</c>.</returns>
    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    /// <summary>A fresh ID: 32 lowercase hex characters.</summary>
    /// <returns>The new ID.</returns>
    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>The ID assigned to <paramref name="context"/>, or a fresh one if none was assigned.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The request's correlation ID.</returns>
    public static string FromHttpContext(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(ItemKey, out var value) && value is string id ? id : Current ?? NewId();
    }

    /// <summary>Stores the ID on the request and on the current async flow.</summary>
    /// <param name="context">The request.</param>
    /// <param name="id">The validated or newly created ID.</param>
    internal static void Assign(HttpContext context, string id)
    {
        context.Items[ItemKey] = id;
        CurrentValue.Value = id;
    }

    #endregion

    #region Private methods

    /// <summary>The accepted shape of an inbound ID, shared with the gateway.</summary>
    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    #endregion
}
