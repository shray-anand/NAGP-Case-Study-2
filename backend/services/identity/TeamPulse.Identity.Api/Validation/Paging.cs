namespace TeamPulse.Identity.Validation;

public static class Paging
{
    /// <summary>
    /// Rows to skip for <paramref name="page"/> (from 1). <c>page</c> has no upper limit, so the
    /// product is computed in 64 bits and capped: a page far past the end is simply empty.
    /// </summary>
    public static int Skip(int page, int pageSize) => (int)Math.Min(int.MaxValue, ((long)page - 1) * pageSize);
}
