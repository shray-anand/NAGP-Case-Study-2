namespace TeamPulse.Identity;

/// <summary>
/// Identity's audit events (data-model.md section 6 <c>LogEvent</c>, research R14). Each takes
/// exactly the listed fields: opaque IDs, plus the categorical <c>role</c> or <c>status</c>. No
/// entry ever carries an email address, a display name, a team name, a password, a hash, a token or
/// a client address (FR-039). Failed sign-ins use the shared <c>auth_failed</c> writer instead.
/// </summary>
public static partial class IdentityLog
{
    public const string Category = "TeamPulse.Identity";

    [LoggerMessage(EventId = 2001, EventName = "signed_in", Level = LogLevel.Information,
        Message = "User {userId} signed in")]
    public static partial void SignedIn(ILogger logger, Guid userId);

    [LoggerMessage(EventId = 2002, EventName = "user_registered", Level = LogLevel.Information,
        Message = "User {userId} registered in team {teamId}")]
    public static partial void UserRegistered(ILogger logger, Guid userId, Guid teamId);

    [LoggerMessage(EventId = 2003, EventName = "team_created", Level = LogLevel.Information,
        Message = "Team {teamId} created by {actorId}")]
    public static partial void TeamCreated(ILogger logger, Guid teamId, string actorId);

    [LoggerMessage(EventId = 2004, EventName = "role_changed", Level = LogLevel.Information,
        Message = "User {userId} given role {role} by {actorId}")]
    public static partial void RoleChanged(ILogger logger, Guid userId, string actorId, string role);

    [LoggerMessage(EventId = 2005, EventName = "status_changed", Level = LogLevel.Information,
        Message = "User {userId} set to {status} by {actorId}")]
    public static partial void StatusChanged(ILogger logger, Guid userId, string actorId, string status);

    [LoggerMessage(EventId = 2006, EventName = "initial_admin_created", Level = LogLevel.Information,
        Message = "Initial administrator {userId} created in team {teamId}")]
    public static partial void InitialAdminCreated(ILogger logger, Guid userId, Guid teamId);

    // Operational, not catalog events: PascalCase names are never written as eventName.
    [LoggerMessage(EventId = 2101, EventName = "DatabaseUnavailable", Level = LogLevel.Warning,
        Message = "The database is not reachable yet ({exceptionType}); retrying")]
    public static partial void DatabaseUnavailable(ILogger logger, string exceptionType);

    [LoggerMessage(EventId = 2102, EventName = "DatabaseMigrated", Level = LogLevel.Information,
        Message = "Migrated the identity database")]
    public static partial void DatabaseMigrated(ILogger logger);
}
