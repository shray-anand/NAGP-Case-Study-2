namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// The request feature <see cref="TeamPulseAuthMiddleware"/> sets for an authenticated request.
/// Unauthenticated requests have no such feature.
/// </summary>
public interface ICallerFeature
{
    #region Properties

    /// <summary>The validated caller.</summary>
    CallerContext Caller { get; }

    #endregion
}
