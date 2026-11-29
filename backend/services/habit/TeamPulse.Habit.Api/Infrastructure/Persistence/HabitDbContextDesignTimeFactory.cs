using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TeamPulse.Habits.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model without starting the service or needing a
/// database. The connection string is a placeholder and is never opened.
/// </summary>
public sealed class HabitDbContextDesignTimeFactory : IDesignTimeDbContextFactory<HabitDbContext>
{
    #region Public methods

    /// <summary>Creates a context for the design-time tools.</summary>
    /// <param name="args">Arguments from the tools, unused.</param>
    /// <returns>The context.</returns>
    public HabitDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HabitDbContext>().UseNpgsql("Host=design-time-only").Options);

    #endregion
}
