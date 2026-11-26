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
    public const string HeaderName = "X-Correlation-ID";

    /// <summary>The logging scope key. Loki queries depend on this exact name.</summary>
    public const string LogScopeKey = "correlationId";

    /// <summary>The tag set on the request's trace span.</summary>
    public const string ActivityTagName = "correlation.id";

    private static readonly object ItemKey = new();
    private static readonly AsyncLocal<string?> CurrentValue = new();

    /// <summary>The correlation ID of the request being processed on this async flow, if any.</summary>
    public static string? Current => CurrentValue.Value;

    public static bool IsValid(string? value) => value is not null && Pattern().IsMatch(value);

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>The ID assigned to <paramref name="context"/>, or a fresh one if none was assigned.</summary>
    public static string FromHttpContext(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.TryGetValue(ItemKey, out var value) && value is string id ? id : Current ?? NewId();
    }

    internal static void Assign(HttpContext context, string id)
    {
        context.Items[ItemKey] = id;
        CurrentValue.Value = id;
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
