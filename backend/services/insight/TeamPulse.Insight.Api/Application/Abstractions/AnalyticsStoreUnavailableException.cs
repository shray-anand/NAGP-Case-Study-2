namespace TeamPulse.Insight.Application.Abstractions;

/// <summary>
/// An analytics store couldn't be read: a timeout, a connection failure, a missing table or another store
/// error (research R9). Handlers log <c>analytics_read_failed</c> with <see cref="Kind"/> and answer
/// <c>503</c> <c>AnalyticsUnavailable</c>.
/// </summary>
public sealed class AnalyticsStoreUnavailableException : Exception
{
    #region Constants and fields

    /// <summary>The kind when none is given.</summary>
    private const string DefaultKind = "error";

    #endregion

    #region Constructors

    /// <summary>Creates the exception with kind <c>error</c>.</summary>
    public AnalyticsStoreUnavailableException()
        : this(DefaultKind)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    public AnalyticsStoreUnavailableException(string kind)
        : this(kind, null)
    {
    }

    /// <summary>Creates the exception with its cause.</summary>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    /// <param name="innerException">The store client's exception.</param>
    public AnalyticsStoreUnavailableException(string kind, Exception? innerException)
        : base($"An analytics store is unavailable ({kind}).", innerException)
    {
        Kind = kind;
    }

    #endregion

    #region Properties

    /// <summary>What went wrong, logged as <c>analytics_read_failed.kind</c>.</summary>
    public string Kind { get; }

    #endregion
}
