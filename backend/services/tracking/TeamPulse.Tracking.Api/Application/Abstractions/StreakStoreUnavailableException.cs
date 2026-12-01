namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>
/// The streak store couldn't be read: a timeout, a connection failure, a missing table or another
/// store error (FR-022). Handlers turn it into a <c>503</c> "try again".
/// </summary>
public sealed class StreakStoreUnavailableException : Exception
{
    #region Constants and fields

    /// <summary>The read took longer than <c>Streaks__TimeoutMs</c>.</summary>
    public const string Timeout = "timeout";

    /// <summary>The store couldn't be reached.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>The table doesn't exist (yet).</summary>
    public const string MissingTable = "missing_table";

    /// <summary>Any other store error.</summary>
    public const string Error = "error";

    #endregion

    #region Constructors

    /// <summary>Creates the exception with no kind, as <see cref="Error"/>.</summary>
    public StreakStoreUnavailableException()
        : this(Error)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="kind">One of the kind constants, logged as <c>streak_read_failed.kind</c>.</param>
    public StreakStoreUnavailableException(string kind)
        : base($"The streak store is unavailable ({kind}).")
    {
        Kind = kind;
    }

    /// <summary>Creates the exception with its cause.</summary>
    /// <param name="kind">One of the kind constants, logged as <c>streak_read_failed.kind</c>.</param>
    /// <param name="innerException">The store client's exception.</param>
    public StreakStoreUnavailableException(string kind, Exception? innerException)
        : base($"The streak store is unavailable ({kind}).", innerException)
    {
        Kind = kind;
    }

    #endregion

    #region Properties

    /// <summary>What went wrong: <see cref="Timeout"/>, <see cref="Unreachable"/>, <see cref="MissingTable"/> or <see cref="Error"/>.</summary>
    public string Kind { get; }

    #endregion
}
