using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>Classifies failed saves and commits.</summary>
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

    /// <summary>
    /// Whether a serializable transaction lost to a concurrent one (SQLSTATE 40001) or to a deadlock
    /// (40P01), wherever the error surfaced: a query, a save or the commit. EF Core can wrap the
    /// Postgres error twice (a "transient failure" around a <see cref="DbUpdateException"/>), so the
    /// whole inner-exception chain is searched. Running the same work again from scratch is the
    /// expected response.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns>True when the transaction should be retried.</returns>
    public static bool IsSerializationFailure(this Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
            {
                return true;
            }
        }

        return false;
    }

    #endregion
}
