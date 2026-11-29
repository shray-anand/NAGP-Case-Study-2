using TeamPulse.BuildingBlocks;
using TeamPulse.Habits.Api;
using TeamPulse.Habits.Application;
using TeamPulse.Habits.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("habit", "/api/habits"));

// The service's own layers (D16): use cases, then the database, outbox and adapters.
builder.Services.AddHabitApplication();
builder.AddHabitInfrastructure();

var app = builder.Build();
app.UseTeamPulseDefaults();
app.MapHabitApi();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
