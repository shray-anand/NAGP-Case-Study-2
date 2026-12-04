namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// A read of a store failed in one of the <see cref="DynamoStoreFailure"/> kinds. Thrown by
/// <see cref="DynamoStore{TMarker}.ReadAsync"/>; each service's infrastructure turns it into its own
/// application exception, which handlers map to <c>503</c>.
/// </summary>
public sealed class DynamoStoreUnavailableException : Exception
{
    #region Constructors

    /// <summary>Creates the exception with kind <see cref="DynamoStoreFailure.Error"/>.</summary>
    public DynamoStoreUnavailableException()
        : this(DynamoStoreFailure.Error)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="kind">One of the <see cref="DynamoStoreFailure"/> kinds.</param>
    public DynamoStoreUnavailableException(string kind)
        : this(kind, null)
    {
    }

    /// <summary>Creates the exception with its cause.</summary>
    /// <param name="kind">One of the <see cref="DynamoStoreFailure"/> kinds.</param>
    /// <param name="innerException">The store client's exception.</param>
    public DynamoStoreUnavailableException(string kind, Exception? innerException)
        : base($"The store is unavailable ({kind}).", innerException)
    {
        Kind = kind;
    }

    #endregion

    #region Properties

    /// <summary>What went wrong: one of the <see cref="DynamoStoreFailure"/> kinds.</summary>
    public string Kind { get; }

    #endregion
}
