namespace TeamPulse.Challenges.Application.Abstractions;

/// <summary>
/// The progress store couldn't be read: a timeout, a connection failure, a missing table or another store
/// error (FR-021). Handlers log <c>progress_read_failed</c> with <see cref="Kind"/> and answer <c>503</c>
/// "try again"; the relational operations never touch the store.
/// </summary>
public sealed class ProgressStoreUnavailableException : Exception
{
    #region Constants and fields

    /// <summary>The kind when none is given.</summary>
    private const string DefaultKind = "error";

    #endregion

    #region Constructors

    /// <summary>Creates the exception with kind <c>error</c>.</summary>
    public ProgressStoreUnavailableException()
        : this(DefaultKind)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    public ProgressStoreUnavailableException(string kind)
        : this(kind, null)
    {
    }

    /// <summary>Creates the exception with its cause.</summary>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    /// <param name="innerException">The store client's exception.</param>
    public ProgressStoreUnavailableException(string kind, Exception? innerException)
        : base($"The progress store is unavailable ({kind}).", innerException)
    {
        Kind = kind;
    }

    #endregion

    #region Properties

    /// <summary>What went wrong, logged as <c>progress_read_failed.kind</c>.</summary>
    public string Kind { get; }

    #endregion
}
