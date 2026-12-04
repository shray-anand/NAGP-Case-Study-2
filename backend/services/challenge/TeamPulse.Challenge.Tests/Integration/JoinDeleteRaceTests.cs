using System.Net;
using Microsoft.EntityFrameworkCore;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// FR-003, clarification Q4, research R2: a first join and a delete of the same empty challenge, run at
/// the same moment, never both succeed. Either the delete wins (<c>204</c>, then the join is <c>404</c>)
/// or the join wins (<c>201</c>, then the delete is <c>409</c>), and no enrollment is ever left without
/// its challenge.
/// </summary>
public sealed class JoinDeleteRaceTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Constants and fields

    /// <summary>How many races to run, each with a fresh challenge.</summary>
    private const int Runs = 50;

    #endregion

    #region Tests

    /// <summary>Every run ends with exactly one success.</summary>
    [Fact]
    public async Task A_join_and_a_delete_never_both_succeed()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var outcomes = new List<(HttpStatusCode Join, HttpStatusCode Delete)>();

        for (var run = 0; run < Runs; run++)
        {
            var member = TestMembers.Create(factory);
            var challenge = await factory.CreateChallengeAsync(admin);
            var joining = factory.JoinAsync(member, challenge.Id);
            var deleting = factory.SendAsync(admin, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}");
            using var join = await joining;
            using var delete = await deleting;
            outcomes.Add((join.StatusCode, delete.StatusCode));

            var exists = await factory.WithDbAsync(db => db.Challenges.AnyAsync(c => c.Id == challenge.Id, TestContext.Current.CancellationToken));
            var enrolled = await factory.WithDbAsync(db => db.Enrollments.AnyAsync(e => e.ChallengeId == challenge.Id, TestContext.Current.CancellationToken));
            if (delete.StatusCode == HttpStatusCode.NoContent)
            {
                Assert.Equal(HttpStatusCode.NotFound, join.StatusCode);
                Assert.False(exists);
                Assert.False(enrolled);
            }
            else
            {
                Assert.Equal(HttpStatusCode.Created, join.StatusCode);
                Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
                Assert.True(exists);
                Assert.True(enrolled);
            }
        }

        // Both orders should occur over 50 runs; report the mix if not, rather than fail on timing.
        TestContext.Current.SendDiagnosticMessage(
            $"join won {outcomes.Count(o => o.Join == HttpStatusCode.Created)}, delete won {outcomes.Count(o => o.Delete == HttpStatusCode.NoContent)}");
    }

    #endregion
}
