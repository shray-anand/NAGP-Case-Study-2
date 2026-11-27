using TeamPulse.Identity.Domain.Common;

namespace TeamPulse.Identity.Domain.Users;

/// <summary>
/// A user account: the aggregate root of the Users context (data-model.md section 2). It enforces:
/// - a manager has exactly one managed team, and nobody else has one (FR-020);
/// - a role or status change never removes the last active administrator (FR-023);
/// - the home team is set at registration and never changes (FR-025).
/// Other aggregates are referenced by ID only. State changes go through the methods below; there
/// are no public setters.
/// </summary>
public sealed class User
{
    #region Constants and fields

    /// <summary>The longest display name, in Unicode scalar values.</summary>
    public const int DisplayNameMaxLength = 100;

    /// <summary>The detail of a refused change that would leave no active administrator.</summary>
    public const string LastAdministratorDetail = "The platform must keep at least one active administrator.";

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private User()
    {
        Email = null!;
        DisplayName = null!;
        PasswordHash = null!;
        Role = null!;
        Status = null!;
    }

    /// <summary>Creates a new, active account.</summary>
    private User(EmailAddress email, string displayName, string passwordHash, UserRole role, Guid teamId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);
        if (!Text.IsTrimmedWithin(displayName, DisplayNameMaxLength))
        {
            throw new DomainException(DomainRule.InvalidValue, "The display name must be 1 to 100 characters, trimmed.");
        }

        Id = Guid.CreateVersion7();
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        Role = role;
        TeamId = teamId;
        ManagedTeamId = null;
        Status = AccountStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }

    #endregion

    #region Properties

    /// <summary>The account's ID: a UUID v7, the token's <c>sub</c>.</summary>
    public Guid Id { get; private set; }

    /// <summary>The normalised email address. Unique.</summary>
    public EmailAddress Email { get; private set; }

    /// <summary>1 to 100 characters, trimmed.</summary>
    public string DisplayName { get; private set; }

    /// <summary>PasswordHasher v3 output. Never returned or logged.</summary>
    public string PasswordHash { get; private set; }

    /// <summary>The account's role.</summary>
    public UserRole Role { get; private set; }

    /// <summary>The home team, set at registration and never changed (FR-025).</summary>
    public Guid TeamId { get; private set; }

    /// <summary>The team a manager views; null for every other role.</summary>
    public Guid? ManagedTeamId { get; private set; }

    /// <summary>Whether the account can sign in.</summary>
    public AccountStatus Status { get; private set; }

    /// <summary>When the account was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the account last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Whether this account counts towards the active administrators (FR-023).</summary>
    public bool IsActiveAdministrator => Role == UserRole.Admin && Status == AccountStatus.Active;

    /// <summary>Whether a correct password signs this account in (FR-022).</summary>
    public bool CanSignIn => Status == AccountStatus.Active;

    #endregion

    #region Public methods

    /// <summary>A self-registered account: always an active employee (FR-002).</summary>
    /// <param name="email">The address, unique across accounts.</param>
    /// <param name="displayName">1 to 100 characters, trimmed.</param>
    /// <param name="passwordHash">The hash of the chosen password.</param>
    /// <param name="teamId">The existing team the user joins.</param>
    /// <param name="now">The creation time.</param>
    /// <returns>The new account.</returns>
    public static User Register(EmailAddress email, string displayName, string passwordHash, Guid teamId, DateTimeOffset now) =>
        new(email, displayName, passwordHash, UserRole.Employee, teamId, now);

    /// <summary>The initial administrator (FR-028).</summary>
    /// <param name="email">The configured address.</param>
    /// <param name="displayName">1 to 100 characters, trimmed.</param>
    /// <param name="passwordHash">The hash of the configured password.</param>
    /// <param name="teamId">The administration team.</param>
    /// <param name="now">The creation time.</param>
    /// <returns>The new account.</returns>
    public static User CreateAdministrator(EmailAddress email, string displayName, string passwordHash, Guid teamId, DateTimeOffset now) =>
        new(email, displayName, passwordHash, UserRole.Admin, teamId, now);

    /// <summary>
    /// Changes the role. <c>manager</c> needs a managed team; any other role clears it. Manager to
    /// manager with another team changes only the team (FR-020, FR-021).
    /// </summary>
    /// <param name="role">The new role.</param>
    /// <param name="managedTeamId">The managed team; required for managers, ignored otherwise.</param>
    /// <param name="otherActiveAdministrators">Active administrators other than this account, counted under the administrator-change lock.</param>
    /// <param name="now">The change time.</param>
    /// <returns>True when something changed; false when the account already had this role and team.</returns>
    /// <exception cref="DomainException">A manager without a team, or the last active administrator would go.</exception>
    public bool ChangeRole(UserRole role, Guid? managedTeamId, int otherActiveAdministrators, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (role == UserRole.Manager && managedTeamId is null)
        {
            throw new DomainException(DomainRule.ManagedTeamRequired, "A manager needs a managed team.");
        }

        return Apply(role, role == UserRole.Manager ? managedTeamId : null, Status, otherActiveAdministrators, now);
    }

    /// <summary>Deactivates or reactivates the account (FR-022).</summary>
    /// <param name="status">The new status.</param>
    /// <param name="otherActiveAdministrators">Active administrators other than this account, counted under the administrator-change lock.</param>
    /// <param name="now">The change time.</param>
    /// <returns>True when the status changed.</returns>
    /// <exception cref="DomainException">The last active administrator would be deactivated.</exception>
    public bool ChangeStatus(AccountStatus status, int otherActiveAdministrators, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(status);
        return Apply(Role, ManagedTeamId, status, otherActiveAdministrators, now);
    }

    /// <summary>Replaces the hash after a sign-in found it weaker than now configured.</summary>
    /// <param name="passwordHash">The new hash of the same password.</param>
    /// <param name="now">The change time.</param>
    public void ReplacePasswordHash(string passwordHash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);
        PasswordHash = passwordHash;
        UpdatedAt = now;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Applies a new role, managed team and status together. Removing an active administrator, by
    /// demotion or deactivation, needs another active administrator to remain.
    /// </summary>
    private bool Apply(UserRole role, Guid? managedTeamId, AccountStatus status, int otherActiveAdministrators, DateTimeOffset now)
    {
        if (role == Role && managedTeamId == ManagedTeamId && status == Status)
        {
            return false;
        }

        var staysActiveAdministrator = role == UserRole.Admin && status == AccountStatus.Active;
        if (IsActiveAdministrator && !staysActiveAdministrator && otherActiveAdministrators < 1)
        {
            throw new DomainException(DomainRule.LastAdministrator, LastAdministratorDetail);
        }

        Role = role;
        ManagedTeamId = managedTeamId;
        Status = status;
        UpdatedAt = now;
        return true;
    }

    #endregion
}
