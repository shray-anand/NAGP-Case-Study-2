using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application.Habits.Models;

namespace TeamPulse.Habits.Application.Abstractions;

/// <summary>The read side of the habit lists (data-model.md section 1 "Lists"). Infrastructure implements it.</summary>
public interface IHabitQueries
{
    #region Public methods

    /// <summary>One page of the caller's own habits, newest first (FR-007).</summary>
    /// <param name="ownerId">The caller's <c>sub</c>.</param>
    /// <param name="filter">The search, type and statuses.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, every item with <c>ownedByCaller: true</c>.</returns>
    Task<PagedResponse<HabitModel>> ListOwnAsync(Guid ownerId, HabitListFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the caller's teammates' shared habits that are active or completed, newest first,
    /// excluding the caller's own (US5).
    /// </summary>
    /// <param name="caller">The caller.</param>
    /// <param name="filter">The search and type; statuses are ignored.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page.</returns>
    Task<PagedResponse<TeamHabitModel>> ListTeamAsync(HabitCaller caller, HabitListFilter filter, PageRequest page, CancellationToken cancellationToken);

    #endregion
}
