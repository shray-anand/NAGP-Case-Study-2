using Microsoft.IdentityModel.Tokens;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>A signed, current token that lacks a required claim (reason <c>missing_claim</c>).</summary>
public sealed class MissingClaimException : SecurityTokenValidationException
{
    #region Constructors

    /// <summary>Creates the exception without naming a claim; required by the standard exception pattern.</summary>
    public MissingClaimException()
    {
    }

    /// <summary>Creates the exception for the claim the token lacks.</summary>
    /// <param name="claim">The name of the missing or invalid claim.</param>
    public MissingClaimException(string claim)
        : base($"The access token has no valid '{claim}' claim.")
    {
        Claim = claim;
    }

    /// <summary>Creates the exception with a message and a cause; required by the standard exception pattern.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public MissingClaimException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion

    #region Properties

    /// <summary>The name of the claim the token lacks, when known.</summary>
    public string? Claim { get; }

    #endregion
}
