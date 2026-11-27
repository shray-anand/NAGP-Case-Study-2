namespace TeamPulse.Identity.Application;

/// <summary>
/// Identity's audit events (data-model.md section 6 <c>LogEvent</c>, research R14). Each takes
/// exactly the listed fields: opaque IDs, plus the categorical <c>role</c> or <c>status</c>. No
/// entry ever carries an email address, a display name, a team name, a password, a hash, a token or
/// a client address (FR-039). Failed sign-ins use the shared <c>auth_failed</c> writer instead.
/// </summary>
public static partial class IdentityLog
{
    #region Constants and fields

    /// <summary>The log category of the audit events.</summary>
    public const string Category = "TeamPulse.Identity";

    #endregion

    #region Public methods

    /// <summary>A user signed in.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The account.</param>
    [LoggerMessage(EventId = 2001, EventName = "signed_in", Level = LogLevel.Information,
        Message = "User {userId} signed in")]
    public static partial void SignedIn(ILogger logger, Guid userId);

    /// <summary>A visitor registered.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The new account.</param>
    /// <param name="teamId">The team it joined.</param>
    [LoggerMessage(EventId = 2002, EventName = "user_registered", Level = LogLevel.Information,
        Message = "User {userId} registered in team {teamId}")]
    public static partial void UserRegistered(ILogger logger, Guid userId, Guid teamId);

    /// <summary>An administrator created a team.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="teamId">The new team.</param>
    /// <param name="actorId">The administrator.</param>
    [LoggerMessage(EventId = 2003, EventName = "team_created", Level = LogLevel.Information,
        Message = "Team {teamId} created by {actorId}")]
    public static partial void TeamCreated(ILogger logger, Guid teamId, string actorId);

    /// <summary>An administrator changed a user's role.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The changed account.</param>
    /// <param name="actorId">The administrator.</param>
    /// <param name="role">The new role.</param>
    [LoggerMessage(EventId = 2004, EventName = "role_changed", Level = LogLevel.Information,
        Message = "User {userId} given role {role} by {actorId}")]
    public static partial void RoleChanged(ILogger logger, Guid userId, string actorId, string role);

    /// <summary>An administrator deactivated or reactivated a user.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The changed account.</param>
    /// <param name="actorId">The administrator.</param>
    /// <param name="status">The new status.</param>
    [LoggerMessage(EventId = 2005, EventName = "status_changed", Level = LogLevel.Information,
        Message = "User {userId} set to {status} by {actorId}")]
    public static partial void StatusChanged(ILogger logger, Guid userId, string actorId, string status);

    /// <summary>The initial administrator was created at first start.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The administrator.</param>
    /// <param name="teamId">The administration team.</param>
    [LoggerMessage(EventId = 2006, EventName = "initial_admin_created", Level = LogLevel.Information,
        Message = "Initial administrator {userId} created in team {teamId}")]
    public static partial void InitialAdminCreated(ILogger logger, Guid userId, Guid teamId);

    #endregion
}
