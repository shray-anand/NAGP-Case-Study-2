using TeamPulse.BuildingBlocks;
using TeamPulse.Tracking.Api;
using TeamPulse.Tracking.Application;
using TeamPulse.Tracking.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("tracking", "/api/tracking"));

// The service's own layers (D16): use cases, then the database, outbox, Habit client and adapters.
builder.Services.AddTrackingApplication();
builder.AddTrackingInfrastructure();

var app = builder.Build();
app.UseTeamPulseDefaults();
app.MapTrackingApi();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
