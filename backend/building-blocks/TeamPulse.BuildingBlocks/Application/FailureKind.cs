namespace TeamPulse.BuildingBlocks.Application;

/// <summary>
/// Why a use case refused a request. <see cref="FailureResults"/> maps each kind to one HTTP status
/// (specs/003-habits-activity-logging research R2).
/// </summary>
public enum FailureKind
{
    /// <summary>Field errors in the request (400).</summary>
    Validation,

    /// <summary>The caller isn't, or can't be, signed in (401).</summary>
    Unauthorized,

    /// <summary>The caller can see the resource but may not change it (403).</summary>
    Forbidden,

    /// <summary>The addressed resource doesn't exist, or the caller can't see it (404).</summary>
    NotFound,

    /// <summary>The change conflicts with the current state (409).</summary>
    Conflict,

    /// <summary>A service the use case depends on couldn't be reached; nothing was changed (503).</summary>
    Unavailable,
}
