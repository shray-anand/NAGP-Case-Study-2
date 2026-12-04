using System.Net;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// <c>getMyProgress</c> (US3, FR-019, FR-020, data-model.md section 6 read rule): the caller's stored
/// <c>countedDays</c> and <c>percentComplete</c>; zeros when not joined, for an unknown challenge, or
/// before the join is processed.
/// </summary>
public sealed class ProgressReadTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>The caller's seeded progress is returned as stored.</summary>
    [Fact]
    public async Task The_callers_progress_is_returned()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, days: 30, target: 4);
        await factory.SeedProgressAsync(member, challenge, [factory.Today, factory.Today.AddDays(1), factory.Today.AddDays(2)]);

        var progress = await ReadAsync(member, challenge.Id);

        Assert.Equal(challenge.Id, progress.ChallengeId);
        Assert.Equal(3, progress.CountedDays);
        Assert.Equal(75, progress.PercentComplete);
    }

    /// <summary>Not joined, an unknown challenge and an unprocessed join all read as zeros.</summary>
    [Fact]
    public async Task No_data_reads_as_zeros()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin);
        using var join = await factory.JoinAsync(member, challenge.Id);

        var unprocessed = await ReadAsync(member, challenge.Id);
        var unknown = await ReadAsync(member, Guid.NewGuid());
        var notJoined = await ReadAsync(TestMembers.Create(factory), challenge.Id);

        Assert.Equal((0, 0), (unprocessed.CountedDays, unprocessed.PercentComplete));
        Assert.Equal((0, 0), (unknown.CountedDays, unknown.PercentComplete));
        Assert.Equal((0, 0), (notJoined.CountedDays, notJoined.PercentComplete));
    }

    #endregion

    #region Private methods

    /// <summary>Reads progress as <paramref name="member"/>, checked against the contract.</summary>
    private async Task<ProgressDto> ReadAsync(TestMember member, Guid challengeId)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challengeId}/progress");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await ChallengeFactory.AssertMatchesContract(response, "getMyProgress");
        return await ChallengeFactory.ReadAsync<ProgressDto>(response);
    }

    #endregion

    #region Nested types

    /// <summary>The <c>Progress</c> response.</summary>
    /// <param name="ChallengeId">The challenge.</param>
    /// <param name="CountedDays">The counted days.</param>
    /// <param name="PercentComplete">The percent complete.</param>
    public sealed record ProgressDto(Guid ChallengeId, int CountedDays, int PercentComplete);

    #endregion
}
