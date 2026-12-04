using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Infrastructure.Persistence;

namespace TeamPulse.Challenges.Infrastructure.Queries;

/// <summary>
/// The EF Core <see cref="IChallengeQueries"/> (research R4): LINQ over the aggregates, read without
/// tracking. The status filters use data-model.md section 1's comparisons against the caller's
/// <c>today</c> in SQL; the date range keeps challenges that overlap it; <c>joined</c> comes from the
/// caller's own enrollments only.
/// </summary>
public sealed class ChallengeQueries : IChallengeQueries
{
    #region Constants and fields

    /// <summary>The request's context.</summary>
    private readonly ChallengeDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="db">The request's context.</param>
    public ChallengeQueries(ChallengeDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<PagedResponse<ChallengeModel>> ListAsync(
        ChallengeListFilter filter, Guid callerId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var today = filter.Today;
        var challenges = Filtered(_db.Challenges.AsNoTracking(), filter, callerId);

        var total = await challenges.CountAsync(cancellationToken);
        var rows = await challenges
            .OrderBy(c => c.StartDate <= today && c.EndDate >= today ? 0 : c.StartDate > today ? 1 : 2)
            .ThenBy(c => c.StartDate)
            .ThenBy(c => c.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(c => new { Challenge = c, Joined = _db.Enrollments.Any(e => e.ChallengeId == c.Id && e.UserId == callerId) })
            .ToListAsync(cancellationToken);
        var items = rows.Select(r => ChallengeModel.From(r.Challenge, r.Joined, today)).ToList();
        return new PagedResponse<ChallengeModel>(items, page.Page, page.Size, total);
    }

    /// <inheritdoc />
    public async Task<ChallengeModel?> GetAsync(Guid challengeId, Guid callerId, DateOnly today, CancellationToken cancellationToken)
    {
        var row = await _db.Challenges.AsNoTracking()
            .Where(c => c.Id == challengeId)
            .Select(c => new { Challenge = c, Joined = _db.Enrollments.Any(e => e.ChallengeId == c.Id && e.UserId == callerId) })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ChallengeModel.From(row.Challenge, row.Joined, today);
    }

    /// <inheritdoc />
    public Task<bool> HasParticipantsAsync(Guid challengeId, CancellationToken cancellationToken) =>
        _db.Enrollments.AnyAsync(e => e.ChallengeId == challengeId, cancellationToken);

    #endregion

    #region Private methods

    /// <summary>Applies the status, activity type, date range and joined filters.</summary>
    private IQueryable<Challenge> Filtered(IQueryable<Challenge> challenges, ChallengeListFilter filter, Guid callerId)
    {
        var today = filter.Today;
        if (filter.Statuses.Count > 0)
        {
            var upcoming = filter.Statuses.Contains(ChallengeStatus.Upcoming);
            var active = filter.Statuses.Contains(ChallengeStatus.Active);
            var ended = filter.Statuses.Contains(ChallengeStatus.Ended);
            challenges = challenges.Where(c =>
                (upcoming && c.StartDate > today)
                || (active && c.StartDate <= today && c.EndDate >= today)
                || (ended && c.EndDate < today));
        }

        if (filter.ActivityType is { } type)
        {
            challenges = challenges.Where(c => c.ActivityType == type);
        }

        if (filter.From is { } from)
        {
            challenges = challenges.Where(c => c.EndDate >= from);
        }

        if (filter.To is { } to)
        {
            challenges = challenges.Where(c => c.StartDate <= to);
        }

        if (filter.Joined is { } joined)
        {
            var joinedIds = _db.Enrollments.Where(e => e.UserId == callerId).Select(e => e.ChallengeId);
            challenges = joined ? challenges.Where(c => joinedIds.Contains(c.Id)) : challenges.Where(c => !joinedIds.Contains(c.Id));
        }

        return challenges;
    }

    #endregion
}
