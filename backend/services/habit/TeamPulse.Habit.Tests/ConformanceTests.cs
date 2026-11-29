using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Habits.Tests.Integration;

namespace TeamPulse.Habits.Tests;

/// <summary>The shared platform behaviour and the Habit contract: every operation is served (research R6).</summary>
public sealed class ConformanceTests(HabitFactory factory)
    : ServiceConformanceTests<Program>(factory), IClassFixture<HabitFactory>;
