using System.Globalization;
using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>
/// The read half of the streak rules against the shared cases (FR-015, specs/004-event-pipeline-streaks
/// research R7): <see cref="StreakSnapshot.CurrentOn"/>, built from each case's processor values, gives
/// the case's read values. The Lambda's tests check the processor values against the same file.
/// </summary>
public sealed class StreakSnapshotCasesTests
{
    #region Tests

    /// <summary>Every case in <c>backend/services/tracking/streak-rules/cases.json</c>.</summary>
    /// <param name="name">The case's name.</param>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Read_values_match_the_shared_case(string name)
    {
        var streakCase = Cases().Single(c => c.GetProperty("name").GetString() == name);
        var expected = streakCase.GetProperty("expected");
        var processor = expected.GetProperty("processor");
        var read = expected.GetProperty("read");
        var latest = processor.GetProperty("latestDoneDate");
        var snapshot = new StreakSnapshot(
            processor.GetProperty("currentStreak").GetInt32(),
            processor.GetProperty("longestStreak").GetInt32(),
            latest.ValueKind == JsonValueKind.Null ? null : Date(latest.GetString()!));
        var today = Date(streakCase.GetProperty("today").GetString()!);

        Assert.Equal(read.GetProperty("currentStreak").GetInt32(), snapshot.CurrentOn(today));
        Assert.Equal(read.GetProperty("longestStreak").GetInt32(), snapshot.LongestStreak);
    }

    /// <summary>The case file has every case the data model's minimum list asks for.</summary>
    [Fact]
    public void The_case_file_has_the_minimum_cases()
    {
        Assert.True(Cases().Count >= 11);
    }

    /// <summary>No streak data reads as "no streak yet": zero and zero, whatever today is.</summary>
    [Fact]
    public void Empty_reads_as_no_streak_yet()
    {
        Assert.Equal(0, StreakSnapshot.Empty.CurrentOn(new DateOnly(2026, 11, 30)));
        Assert.Equal(0, StreakSnapshot.Empty.LongestStreak);
    }

    /// <summary>The case names, for <see cref="Read_values_match_the_shared_case"/>.</summary>
    /// <returns>One row per case.</returns>
    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var streakCase in Cases())
        {
            data.Add(streakCase.GetProperty("name").GetString()!);
        }

        return data;
    }

    #endregion

    #region Private methods

    /// <summary>The shared cases, read from the repository.</summary>
    private static List<JsonElement> Cases()
    {
        var path = RepositoryPaths.Combine("backend", "services", "tracking", "streak-rules", "cases.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }

    /// <summary>A <c>YYYY-MM-DD</c> date.</summary>
    private static DateOnly Date(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    #endregion
}
