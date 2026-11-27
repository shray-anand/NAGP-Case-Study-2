using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TeamPulse.Identity.Data;

public static class DbErrors
{
    /// <summary>
    /// Whether saving failed on a unique index, optionally a specific one. Npgsql leaves the
    /// conflicting values out of the error unless <c>Include Error Detail</c> is set, which it never is.
    /// </summary>
    public static bool IsUniqueViolation(this DbUpdateException exception, string? constraint = null) =>
        exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
        && (constraint is null || postgres.ConstraintName == constraint);
}
