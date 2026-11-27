using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Security;

/// <summary>
/// Password hashing with ASP.NET Core Identity's <see cref="PasswordHasher{TUser}"/>
/// (specs/002-identity research R2): format v3, PBKDF2-HMAC-SHA512 at 210,000 iterations with a
/// 128-bit salt. A hash is never returned by an API or logged.
/// </summary>
public sealed class PasswordHashing
{
    #region Constants and fields

    /// <summary>The OWASP recommendation for PBKDF2-HMAC-SHA512.</summary>
    public const int IterationCount = 210_000;

    /// <summary>The framework hasher. Its user argument is unused by format v3, so it is a marker type.</summary>
    private readonly PasswordHasher<HashedAccount> _hasher = new(Options.Create(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = IterationCount,
    }));

    /// <summary>
    /// A hash of a random password, computed once at startup. Unknown accounts and throttled
    /// attempts are verified against it, so they cost the same time as a wrong password.
    /// </summary>
    private readonly string _dummyHash;

    #endregion

    #region Constructors

    /// <summary>Creates the hasher and computes the dummy hash.</summary>
    public PasswordHashing()
    {
        _dummyHash = Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));
    }

    #endregion

    #region Public methods

    /// <summary>Hashes <paramref name="password"/> with a new random salt.</summary>
    /// <param name="password">The password exactly as entered, not trimmed.</param>
    /// <returns>The encoded hash, including its format, iteration count and salt.</returns>
    public string Hash(string password) => _hasher.HashPassword(HashedAccount.Instance, password);

    /// <summary>Checks <paramref name="password"/> against a stored <paramref name="hash"/>.</summary>
    /// <param name="hash">The stored hash, as returned by <see cref="Hash"/>.</param>
    /// <param name="password">The password exactly as entered.</param>
    /// <returns>Whether it matched, and whether the hash should be replaced with a stronger one.</returns>
    public PasswordCheck Verify(string hash, string password) =>
        _hasher.VerifyHashedPassword(HashedAccount.Instance, hash, password) switch
        {
            PasswordVerificationResult.Success => PasswordCheck.Succeeded,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SucceededRehashNeeded,
            _ => PasswordCheck.Failed,
        };

    /// <summary>Spends the time of one verification without checking anything.</summary>
    /// <param name="password">The password that was entered, so the work matches a real check.</param>
    public void VerifyDummy(string password) =>
        _hasher.VerifyHashedPassword(HashedAccount.Instance, _dummyHash, password);

    #endregion

    #region Nested types

    /// <summary>The user type argument of <see cref="PasswordHasher{TUser}"/>, which v3 never reads.</summary>
    private sealed class HashedAccount
    {
        /// <summary>The single instance passed to the hasher.</summary>
        public static readonly HashedAccount Instance = new();
    }

    #endregion
}
