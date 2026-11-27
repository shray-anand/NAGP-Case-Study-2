using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>
/// The caller's own account, from the current stored state (FR-026). It takes no user ID, so
/// nobody can read another person's account here (FR-027).
/// </summary>
public sealed class GetOwnAccountHandler
{
    #region Constants and fields

    /// <summary>Reads the account.</summary>
    private readonly IAccountQueries _accounts;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="accounts">Reads the account.</param>
    public GetOwnAccountHandler(IAccountQueries accounts)
    {
        _accounts = accounts;
    }

    #endregion

    #region Public methods

    /// <summary>Reads the caller's account.</summary>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The account, or unauthorized when it no longer exists, for example after a reset.</returns>
    public async Task<Result<Account>> HandleAsync(CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var account = Guid.TryParse(caller.UserId, out var id) ? await _accounts.FindAsync(id, cancellationToken) : null;
        return account is null ? Failure.Unauthorized() : account;
    }

    #endregion
}
