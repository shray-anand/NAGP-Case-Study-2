using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Security;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Startup;

/// <summary>
/// Prepares the database before the service accepts requests (research R5). Hosted services start
/// before the web server, so this finishes first. It waits for the database, applies pending
/// migrations and creates the initial administrator. If it throws, the host fails to start and
/// <c>RunTeamPulse</c> exits with code 1.
/// </summary>
public sealed class DatabaseInitializer(
    IServiceScopeFactory scopes,
    IOptions<InitialAdminOptions> initialAdmin,
    PasswordHashing hashing,
    TimeProvider time,
    ILogger<DatabaseInitializer> logger) : IHostedService
{
    /// <summary>How long startup waits for the database before giving up.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(60);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        await WaitForDatabaseAsync(db, cancellationToken);

        // EF Core 9 and later take a database lock while migrating, so two tasks starting together
        // don't race.
        await db.Database.MigrateAsync(cancellationToken);
        IdentityLog.DatabaseMigrated(logger);

        await EnsureInitialAdminAsync(db, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task WaitForDatabaseAsync(IdentityDbContext db, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var delay = TimeSpan.FromMilliseconds(500);
        while (true)
        {
            try
            {
                // A plain connection: EF would wrap transient errors in InvalidOperationException.
                await using var connection = new NpgsqlConnection(db.Database.GetConnectionString());
                await connection.OpenAsync(cancellationToken);
                return;
            }
            catch (Exception e) when (e is NpgsqlException or SocketException or TimeoutException
                && Stopwatch.GetElapsedTime(started) < WaitLimit)
            {
                // Only the type: a connection error message can name the host or the user.
                IdentityLog.DatabaseUnavailable(logger, e.GetType().Name);
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, TimeSpan.FromSeconds(5).Ticks));
            }
        }
    }

    /// <summary>
    /// Creates the initial team and administrator once (FR-028, FR-030). A user with the configured
    /// email address, whatever its role, means it is already done; restarts never change the
    /// password. A unique violation from a second task doing the same at the same moment counts as
    /// already done.
    /// </summary>
    private async Task EnsureInitialAdminAsync(IdentityDbContext db, CancellationToken cancellationToken)
    {
        var options = initialAdmin.Value;
        var email = EmailAddress.Normalize(options.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return;
        }

        var now = time.GetUtcNow();
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var normalizedTeam = Team.Normalize(options.TeamName);
            var team = await db.Teams.FirstOrDefaultAsync(t => t.NormalizedName == normalizedTeam, cancellationToken);
            if (team is null)
            {
                team = Team.Create(options.TeamName, now);
                db.Teams.Add(team);
            }

            var admin = new User
            {
                Id = Guid.CreateVersion7(),
                Email = email,
                DisplayName = InitialAdminOptions.DisplayName,
                PasswordHash = hashing.Hash(options.Password),
                Role = Roles.Admin,
                TeamId = team.Id,
                ManagedTeamId = null,
                Status = FieldRules.Active,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.Users.Add(admin);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            IdentityLog.InitialAdminCreated(logger, admin.Id, team.Id);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            // Another task created the team or the administrator first.
        }
    }
}
