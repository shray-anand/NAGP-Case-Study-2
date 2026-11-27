namespace TeamPulse.Identity.Application.Validation;

/// <summary>
/// Field errors collected for one request. <c>Api/</c> turns them into a <c>400</c>
/// <c>ValidationProblem</c> with <c>errors</c> keyed by camelCase field names (FR-036, research R9).
/// </summary>
public sealed class FieldErrors
{
    #region Constants and fields

    /// <summary>Messages per field, in the order they were added.</summary>
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    #endregion

    #region Properties

    /// <summary>Whether any field failed.</summary>
    public bool HasErrors => _errors.Count > 0;

    /// <summary>A snapshot of the errors: messages per field.</summary>
    public IReadOnlyDictionary<string, string[]> Errors =>
        _errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal);

    #endregion

    #region Public methods

    /// <summary>Adds <paramref name="message"/> to <paramref name="field"/>, once.</summary>
    /// <param name="field">The camelCase request field.</param>
    /// <param name="message">The field rule's message.</param>
    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            _errors[field] = messages = [];
        }

        if (!messages.Contains(message, StringComparer.Ordinal))
        {
            messages.Add(message);
        }
    }

    #endregion
}
