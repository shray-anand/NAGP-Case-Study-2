using TeamPulse.BuildingBlocks.Security;
using TeamPulse.Identity.Application.Accounts;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>The <c>Session</c> response shape (FR-015).</summary>
public sealed class SessionResponseTests
{
    #region Tests

    /// <summary>The response carries the token, the <c>Bearer</c> type and the token's expiry unchanged.</summary>
    [Fact]
    public void A_session_is_a_bearer_token_with_its_expiry()
    {
        var expiresAt = new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

        var session = SessionResponse.From(new IssuedToken("header.payload.signature", expiresAt));

        Assert.Equal(new SessionResponse("header.payload.signature", "Bearer", expiresAt), session);
    }

    #endregion
}
