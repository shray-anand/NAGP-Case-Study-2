using System.Diagnostics.CodeAnalysis;

namespace TeamPulse.Identity.Application.Common;

/// <summary>The outcome of a use case: a value, or a <see cref="Failure"/>. Never an HTTP type.</summary>
/// <typeparam name="T">The value type.</typeparam>
public readonly record struct Result<T>
{
    #region Constructors

    /// <summary>A successful result.</summary>
    /// <param name="value">The value.</param>
    public Result(T value)
    {
        Value = value;
        Failure = null;
    }

    /// <summary>A failed result.</summary>
    /// <param name="failure">The failure.</param>
    public Result(Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        Value = default;
        Failure = failure;
    }

    #endregion

    #region Properties

    /// <summary>The value, when the use case succeeded.</summary>
    public T? Value { get; }

    /// <summary>The failure, when the use case refused the request.</summary>
    public Failure? Failure { get; }

    /// <summary>Whether the use case succeeded.</summary>
    [MemberNotNullWhen(false, nameof(Failure))]
    public bool IsSuccess => Failure is null;

    #endregion

    #region Public methods

    /// <summary>Wraps a value.</summary>
    /// <param name="value">The value.</param>
    public static implicit operator Result<T>(T value) => new(value);

    /// <summary>Wraps a failure.</summary>
    /// <param name="failure">The failure.</param>
    public static implicit operator Result<T>(Failure failure) => new(failure);

    #endregion
}
