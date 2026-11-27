using System.Security.Cryptography;
using System.Text;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>The keys of the sign-in throttle (data-model.md section 3). Neither address is kept readable.</summary>
public static class SignInThrottleKey
{
    #region Public methods

    /// <summary>
    /// <c>SignInThrottle.throttle_key</c>: lowercase hex SHA-256 of the normalised email address, a
    /// <c>|</c> and the client address.
    /// </summary>
    /// <param name="normalizedEmail">The normalised email address.</param>
    /// <param name="clientAddress">The resolved client address.</param>
    /// <returns>64 lowercase hex characters.</returns>
    public static string Key(string normalizedEmail, string clientAddress) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{normalizedEmail}|{clientAddress}")));

    /// <summary><c>LogEvent.attemptKey</c>: the first 16 characters of the throttle key.</summary>
    /// <param name="throttleKey">A key from <see cref="Key"/>.</param>
    /// <returns>16 lowercase hex characters that link repeated attempts in the logs.</returns>
    public static string AttemptKey(string throttleKey)
    {
        ArgumentNullException.ThrowIfNull(throttleKey);
        return throttleKey[..16];
    }

    #endregion
}
