using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>A user row as stored, with the value objects as their string values, for assertions.</summary>
/// <param name="Id">The account ID.</param>
/// <param name="Email">The normalised email address.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="PasswordHash">The stored hash.</param>
/// <param name="Role">The role value.</param>
/// <param name="TeamId">The home team.</param>
/// <param name="ManagedTeamId">The managed team, if any.</param>
/// <param name="Status">The status value.</param>
/// <param name="UpdatedAt">When the account last changed.</param>
public sealed record StoredUser(
    Guid Id, string Email, string DisplayName, string PasswordHash, string Role, Guid TeamId, Guid? ManagedTeamId, string Status, DateTimeOffset UpdatedAt)
{
    #region Public methods

    /// <summary>The snapshot of <paramref name="user"/>, or null.</summary>
    /// <param name="user">A user read from the database.</param>
    /// <returns>The snapshot.</returns>
    public static StoredUser? From(User? user) => user is null
        ? null
        : new(user.Id, user.Email.Value, user.DisplayName, user.PasswordHash, user.Role.Value, user.TeamId, user.ManagedTeamId, user.Status.Value, user.UpdatedAt);

    #endregion
}
