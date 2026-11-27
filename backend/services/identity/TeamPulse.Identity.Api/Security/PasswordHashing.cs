using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using TeamPulse.Identity.Data;

namespace TeamPulse.Identity.Security;

/// <summary>The outcome of checking a password against a stored hash.</summary>
public enum PasswordCheck
{
    Failed,
    Succeeded,

    /// <summary>Correct, but the stored hash uses fewer iterations than now configured.</summary>
    SucceededRehashNeeded,
}

/// <summary>
/// Password hashing with ASP.NET Core Identity's <see cref="PasswordHasher{TUser}"/> (research R2):
/// format v3, PBKDF2-HMAC-SHA512 at 210,000 iterations with a 128-bit salt. The output is
/// <c>User.password_hash</c>, which is never returned or logged.
/// </summary>
public sealed class PasswordHashing
{
    /// <summary>The OWASP recommendation for PBKDF2-HMAC-SHA512.</summary>
    public const int IterationCount = 210_000;

    private readonly PasswordHasher<User> _hasher = new(Options.Create(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = IterationCount,
    }));

    // Verified against for unknown email addresses and throttled attempts, so those cost the same
    // as a wrong password (FR-012). Computed once, when the service starts.
    private readonly string _dummyHash;

    public PasswordHashing()
    {
        _dummyHash = Hash(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)));
    }

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public PasswordCheck Verify(string hash, string password) => _hasher.VerifyHashedPassword(null!, hash, password) switch
    {
        PasswordVerificationResult.Success => PasswordCheck.Succeeded,
        PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SucceededRehashNeeded,
        _ => PasswordCheck.Failed,
    };

    /// <summary>Spends the time of one verification without checking anything.</summary>
    public void VerifyDummy(string password) => _hasher.VerifyHashedPassword(null!, _dummyHash, password);
}
