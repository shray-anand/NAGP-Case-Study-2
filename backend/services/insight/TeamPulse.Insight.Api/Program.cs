using TeamPulse.BuildingBlocks;
using TeamPulse.Insight.Api;
using TeamPulse.Insight.Application;
using TeamPulse.Insight.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("insight", "/api/insights"));

// A query model (D16, research R2): use cases, then the two analytics stores.
builder.Services.AddInsightApplication();
builder.AddInsightInfrastructure();

var app = builder.Build();
app.UseTeamPulseDefaults();
app.MapInsightApi();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
