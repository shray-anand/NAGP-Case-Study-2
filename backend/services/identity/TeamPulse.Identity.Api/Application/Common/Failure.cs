using TeamPulse.Identity.Application.Validation;

namespace TeamPulse.Identity.Application.Common;

/// <summary>A refused request: its kind, plus a detail or the field errors.</summary>
/// <param name="Kind">Why the request was refused.</param>
/// <param name="Detail">The problem detail shown to the caller, if any. Never contains personal data.</param>
/// <param name="Errors">Field errors keyed by camelCase request field; validation failures only.</param>
public sealed record Failure(FailureKind Kind, string? Detail, IReadOnlyDictionary<string, string[]>? Errors)
{
    #region Public methods

    /// <summary>A validation failure with the collected field errors.</summary>
    /// <param name="errors">The field errors; at least one.</param>
    /// <returns>The failure.</returns>
    public static Failure Validation(FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return new(FailureKind.Validation, null, errors.Errors);
    }

    /// <summary>A validation failure with one field error.</summary>
    /// <param name="field">The camelCase request field.</param>
    /// <param name="message">The field rule's message.</param>
    /// <returns>The failure.</returns>
    public static Failure Validation(string field, string message)
    {
        var errors = new FieldErrors();
        errors.Add(field, message);
        return Validation(errors);
    }

    /// <summary>An authentication failure.</summary>
    /// <param name="detail">The detail, or null for the default.</param>
    /// <returns>The failure.</returns>
    public static Failure Unauthorized(string? detail = null) => new(FailureKind.Unauthorized, detail, null);

    /// <summary>A missing resource.</summary>
    /// <returns>The failure.</returns>
    public static Failure NotFound() => new(FailureKind.NotFound, null, null);

    /// <summary>A conflict with the current state.</summary>
    /// <param name="detail">What conflicts, without naming anything personal.</param>
    /// <returns>The failure.</returns>
    public static Failure Conflict(string detail) => new(FailureKind.Conflict, detail, null);

    #endregion
}
