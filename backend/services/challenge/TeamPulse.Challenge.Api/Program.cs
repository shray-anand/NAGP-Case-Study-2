using TeamPulse.BuildingBlocks;
using TeamPulse.Challenges.Api;
using TeamPulse.Challenges.Application;
using TeamPulse.Challenges.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("challenge", "/api/challenges"));

// The service's own layers (D16): use cases, then the database, outbox and progress store.
builder.Services.AddChallengeApplication();
builder.AddChallengeInfrastructure();

var app = builder.Build();
app.UseTeamPulseDefaults();
app.MapChallengeApi();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
