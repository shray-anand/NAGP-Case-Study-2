using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks;
using TeamPulse.Identity;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Security;
using TeamPulse.Identity.Startup;

var builder = WebApplication.CreateBuilder(args);
builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("identity", "/api/identity"));

builder.Services.AddSingleton(TimeProvider.System);
SigningOptions.Register(builder.Services);
DatabaseOptions.Register(builder.Services);
InitialAdminOptions.Register(builder.Services);
SignInOptions.Register(builder.Services);

builder.Services.AddDbContext<IdentityDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString()));
builder.Services.AddSingleton<PasswordHashing>();
builder.Services.AddSingleton<TokenIssuer>();
builder.Services.AddScoped<SignInThrottle>();
// Registered before the web server starts, so the schema is ready before the first request.
builder.Services.AddHostedService<DatabaseInitializer>();

// EF Core: keep the migration lines, drop per-command logs. Commands are parameterised, but their
// failures are reported once as unhandled_exception or handled as 409 by the endpoints.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Migrations", LogLevel.Information);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.None);

var app = builder.Build();
app.UseTeamPulseDefaults();
app.MapIdentityApi();
return app.RunTeamPulse();

/// <summary>Entry point, public so tests can host the service with WebApplicationFactory.</summary>
public partial class Program;
