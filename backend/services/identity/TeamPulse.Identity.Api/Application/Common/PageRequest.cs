namespace TeamPulse.Identity.Application.Common;

/// <summary>A validated page of a list endpoint.</summary>
/// <param name="Page">The page number, from 1.</param>
/// <param name="Size">Items per page, 1 to 100.</param>
public sealed record PageRequest(int Page, int Size)
{
    #region Properties

    /// <summary>
    /// Rows to skip. <c>page</c> has no upper limit, so the product is computed in 64 bits and
    /// capped: a page far past the end is simply empty.
    /// </summary>
    public int Skip => (int)Math.Min(int.MaxValue, ((long)Page - 1) * Size);

    #endregion
}
