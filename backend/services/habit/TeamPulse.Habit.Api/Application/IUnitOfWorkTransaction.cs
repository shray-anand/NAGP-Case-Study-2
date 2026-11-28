namespace TeamPulse.Habits.Application;

/// <summary>A database transaction. Disposing it without committing rolls it back.</summary>
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    #region Public methods

    /// <summary>Commits every change saved since the transaction began, then wakes the outbox publisher.</summary>
    /// <param name="cancellationToken">Cancels the commit.</param>
    /// <returns>A task that completes when the transaction is committed.</returns>
    Task CommitAsync(CancellationToken cancellationToken);

    #endregion
}
