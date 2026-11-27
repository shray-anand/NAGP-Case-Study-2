using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Security;
using TeamPulse.Identity.Api;
using TeamPulse.Identity.Api.Accounts;
using TeamPulse.Identity.Application;
using TeamPulse.Identity.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("identity", "/api/identity"));

// Shared plumbing: password hashing and token issuing (D18), then the service's own layers.
builder.Services.AddTeamPulseTokenIssuing();
builder.Services.AddIdentityApplication();
builder.AddIdentityInfrastructure();
SignInOptions.Register(builder.Services);

var app = builder.Build();
app.UseTeamPulseDefaults();
app.MapIdentityApi();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
