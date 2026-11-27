using Microsoft.AspNetCore.Http;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>Reads the <see cref="CallerContext"/> from a request.</summary>
public static class CallerContextExtensions
{
    #region Public methods

    /// <summary>The validated caller of this request.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The caller.</returns>
    /// <exception cref="InvalidOperationException">The request has no authenticated caller.</exception>
    public static CallerContext GetCaller(this HttpContext context) => CallerContext.FromHttpContext(context);

    #endregion
}
