using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeamPulse.Notification.Events;

/// <summary>
/// Reads one JSON object strictly, the way its contract's JSON Schema would check it (research R4):
/// each member is read with its type, format, enum, pattern and range, and
/// <see cref="RejectUndeclared"/> refuses members nobody asked for (<c>additionalProperties:
/// false</c>). Problems name the JSON path and the check, never a value from the message, because
/// they reach logs and the dead-letter queue (FR-024).
/// </summary>
internal sealed partial class StrictObject
{
    #region Constants and fields

    /// <summary>The object being read.</summary>
    private readonly JsonElement _element;

    /// <summary>The object's JSON path, for example <c>data</c>.</summary>
    private readonly string _path;

    /// <summary>The members read so far, which <see cref="RejectUndeclared"/> allows.</summary>
    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);

    /// <summary>The problems found so far, in reading order.</summary>
    private readonly List<string> _problems = [];

    #endregion

    #region Constructors

    /// <summary>Starts reading <paramref name="element"/>, which must be a JSON object.</summary>
    /// <param name="element">The value to read.</param>
    /// <param name="path">Its JSON path.</param>
    public StrictObject(JsonElement element, string path)
    {
        _element = element;
        _path = path;
        if (element.ValueKind != JsonValueKind.Object)
        {
            _problems.Add($"{path}: expected an object");
        }
    }

    #endregion

    #region Properties

    /// <summary>The first problem found, or null when everything read so far is valid.</summary>
    public string? FirstProblem => _problems.Count > 0 ? _problems[0] : null;

    #endregion

    #region Public methods

    /// <summary>A required lower-case or upper-case UUID (<c>format: uuid</c>).</summary>
    /// <param name="name">The member.</param>
    /// <returns>The value, or <see cref="Guid.Empty"/> after a problem.</returns>
    public Guid Uuid(string name) =>
        Parse(name, "is not a valid uuid", Guid.Empty, static (string text, out Guid value) => Guid.TryParseExact(text, "D", out value));

    /// <summary>A required string from a fixed list (<c>enum</c>).</summary>
    /// <param name="name">The member.</param>
    /// <param name="allowed">The allowed values.</param>
    /// <returns>The value, or an empty string after a problem.</returns>
    public string Enum(string name, IReadOnlyCollection<string> allowed) =>
        Parse(name, "is not one of the allowed values", string.Empty, (string text, out string value) =>
        {
            value = text;
            return allowed.Contains(text);
        });

    /// <summary>A required member that is either a string from a fixed list or <c>null</c> (<c>oneOf</c> with <c>null</c>).</summary>
    /// <param name="name">The member.</param>
    /// <param name="allowed">The allowed values.</param>
    /// <returns>The value, or null for JSON <c>null</c> or after a problem.</returns>
    public string? NullableEnum(string name, IReadOnlyCollection<string> allowed)
    {
        if (Member(name) is not { } value)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String && allowed.Contains(value.GetString()!)
            ? value.GetString()
            : Fail<string?>(name, "is neither null nor one of the allowed values", null, missing: false);
    }

    /// <summary>A required string matching <paramref name="pattern"/> (<c>pattern</c>).</summary>
    /// <param name="name">The member.</param>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The value, or an empty string after a problem.</returns>
    public string Pattern(string name, Regex pattern) =>
        Parse(name, $"does not match {pattern}", string.Empty, (string text, out string value) =>
        {
            value = text;
            return pattern.IsMatch(text);
        });

    /// <summary>An optional string matching <paramref name="pattern"/>.</summary>
    /// <param name="name">The member.</param>
    /// <param name="pattern">The pattern.</param>
    /// <returns>The value, or null when absent or after a problem.</returns>
    public string? OptionalPattern(string name, Regex pattern)
    {
        _declared.Add(name);
        if (_element.ValueKind != JsonValueKind.Object || !_element.TryGetProperty(name, out _))
        {
            return null;
        }

        return Pattern(name, pattern) is { Length: > 0 } text ? text : null;
    }

    /// <summary>A required full date, <c>YYYY-MM-DD</c> (<c>format: date</c>).</summary>
    /// <param name="name">The member.</param>
    /// <returns>The value, or the minimum date after a problem.</returns>
    public DateOnly Date(string name) =>
        Parse(name, "is not a valid date", DateOnly.MinValue, static (string text, out DateOnly value) =>
        {
            value = DateOnly.MinValue;
            return DatePattern().IsMatch(text)
                && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        });

    /// <summary>A required RFC 3339 date-time with an offset or <c>Z</c> (<c>format: date-time</c>).</summary>
    /// <param name="name">The member.</param>
    /// <returns>The value, or the minimum time after a problem.</returns>
    public DateTimeOffset DateTime(string name) =>
        Parse(name, "is not a valid date-time", DateTimeOffset.MinValue, static (string text, out DateTimeOffset value) =>
        {
            value = DateTimeOffset.MinValue;
            return DateTimePattern().IsMatch(text)
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);
        });

    /// <summary>A required integer within <paramref name="minimum"/> and <paramref name="maximum"/>.</summary>
    /// <param name="name">The member.</param>
    /// <param name="minimum">The smallest allowed value.</param>
    /// <param name="maximum">The largest allowed value, or null for none.</param>
    /// <returns>The value, or 0 after a problem.</returns>
    public int Integer(string name, int minimum, int? maximum = null)
    {
        if (Member(name) is not { } value)
        {
            return 0;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var number))
        {
            return Fail(name, "is not an integer", 0, missing: false);
        }

        if (number < minimum)
        {
            return Fail(name, $"is below the minimum {minimum}", 0, missing: false);
        }

        if (maximum is { } max && number > max)
        {
            return Fail(name, $"is above the maximum {max}", 0, missing: false);
        }

        return (int)number;
    }

    /// <summary>A required JSON object, returned unread.</summary>
    /// <param name="name">The member.</param>
    /// <returns>The object, or null after a problem.</returns>
    public JsonElement? Object(string name)
    {
        if (Member(name) is not { } value)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Object ? value : Fail<JsonElement?>(name, "is not an object", null, missing: false);
    }

    /// <summary>Reports every member that wasn't read (<c>additionalProperties: false</c>).</summary>
    public void RejectUndeclared()
    {
        if (_element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in _element.EnumerateObject())
        {
            if (!_declared.Contains(property.Name))
            {
                // A member name comes from the sender, not from a person; it is a key, never a value.
                _problems.Add($"{_path}: property '{property.Name}' is not declared");
            }
        }
    }

    #endregion

    #region Private methods

    /// <summary>A required member, or null after reporting it missing.</summary>
    private JsonElement? Member(string name)
    {
        _declared.Add(name);
        if (_element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (_element.TryGetProperty(name, out var value))
        {
            return value;
        }

        _problems.Add($"{_path}: required property '{name}' is missing");
        return null;
    }

    /// <summary>A required string member, or null after reporting it missing or of another type.</summary>
    private string? String(string name)
    {
        if (Member(name) is not { } value)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        _problems.Add($"{_path}.{name}: is not a string");
        return null;
    }

    /// <summary>A required string member converted by <paramref name="parse"/>; <paramref name="fallback"/> after a problem.</summary>
    private T Parse<T>(string name, string problem, T fallback, TryParse<T> parse)
    {
        if (String(name) is not { } text)
        {
            return fallback;
        }

        return parse(text, out var value) ? value : Fail(name, problem, fallback, missing: false);
    }

    /// <summary>Records a problem for <paramref name="name"/> unless it was already reported missing, and returns <paramref name="fallback"/>.</summary>
    private T Fail<T>(string name, string problem, T fallback, bool missing)
    {
        if (!missing)
        {
            _problems.Add($"{_path}.{name}: {problem}");
        }

        return fallback;
    }

    /// <summary>The shape of a full date, checked before parsing so <c>2026-1-5</c> fails.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    /// <summary>The shape of an RFC 3339 date-time, which <c>DateTimeOffset.TryParse</c> alone accepts too loosely.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex DateTimePattern();

    #endregion

    #region Nested types

    /// <summary>Converts a member's text; false when the text breaks the check.</summary>
    private delegate bool TryParse<T>(string text, out T value);

    #endregion
}
