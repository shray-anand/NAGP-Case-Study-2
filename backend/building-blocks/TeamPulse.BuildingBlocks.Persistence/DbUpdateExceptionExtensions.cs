using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>Classifies failed saves.</summary>
public static class DbUpdateExceptionExtensions
{
    #region Public methods

    /// <summary>
    /// Whether saving failed on a unique index, optionally a specific one. Npgsql leaves the
    /// conflicting values out of the error unless <c>Include Error Detail</c> is set, which it never is.
    /// </summary>
    /// <param name="exception">The failed save.</param>
    /// <param name="constraint">The index name to match, or <c>null</c> for any unique index.</param>
    /// <returns>True for a unique violation (of <paramref name="constraint"/>, when given).</returns>
    public static bool IsUniqueViolation(this DbUpdateException exception, string? constraint = null) =>
        exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
        && (constraint is null || postgres.ConstraintName == constraint);

    #endregion
}
