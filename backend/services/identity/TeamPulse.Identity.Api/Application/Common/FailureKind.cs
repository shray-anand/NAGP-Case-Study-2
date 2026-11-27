namespace TeamPulse.Identity.Application.Common;

/// <summary>Why a use case refused a request. <c>Api/</c> maps each kind to one HTTP status.</summary>
public enum FailureKind
{
    /// <summary>Field errors in the request (400).</summary>
    Validation,

    /// <summary>The caller isn't, or can't be, signed in (401).</summary>
    Unauthorized,

    /// <summary>The addressed resource doesn't exist (404).</summary>
    NotFound,

    /// <summary>The change conflicts with the current state (409).</summary>
    Conflict,
}
