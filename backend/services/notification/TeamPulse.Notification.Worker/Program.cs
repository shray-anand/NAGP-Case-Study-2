using TeamPulse.BuildingBlocks;
using TeamPulse.Notification;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("notification", null));

// The worker (D16): queue consumer, handlers, store and notification sink. No public API: /health only.
builder.AddNotificationWorker();

var app = builder.Build();
app.UseTeamPulseDefaults();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
