using System.Text.RegularExpressions;

namespace TeamPulse.Identity.Validation;

/// <summary>
/// Email addresses (data-model.md section 5 <c>FieldRule.email</c>): compared and stored trimmed
/// and lower-cased, so <c>Ana@Corp.com </c> and <c>ana@corp.com</c> are the same account.
/// </summary>
public static partial class EmailAddress
{
    public const int MinLength = 3;
    public const int MaxLength = 254;

    /// <summary>The stored and compared form of an address.</summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToLowerInvariant();
    }

    /// <summary>Whether a normalised address has a valid length and shape.</summary>
    public static bool IsValid(string normalized) =>
        normalized.Length is >= MinLength and <= MaxLength && Shape().IsMatch(normalized);

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();
}
