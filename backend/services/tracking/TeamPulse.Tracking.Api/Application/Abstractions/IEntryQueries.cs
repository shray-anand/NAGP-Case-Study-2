using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application.Entries.Models;

namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>The read side of the entry list (data-model.md section 2 "Lists"). Infrastructure implements it.</summary>
public interface IEntryQueries
{
    #region Public methods

    /// <summary>
    /// One page of the caller's own entries, newest day first, then by habit (FR-019). Always filtered
    /// by the caller's <c>sub</c> (FR-020).
    /// </summary>
    /// <param name="ownerId">The caller's <c>sub</c>.</param>
    /// <param name="filter">The filters.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page.</returns>
    Task<PagedResponse<ActivityEntryModel>> ListAsync(Guid ownerId, EntryListFilter filter, PageRequest page, CancellationToken cancellationToken);

    #endregion
}
