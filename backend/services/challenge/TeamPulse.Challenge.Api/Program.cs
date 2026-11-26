using TeamPulse.BuildingBlocks;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("challenge", "/api/challenges"));

var app = builder.Build();
app.UseTeamPulseDefaults();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
