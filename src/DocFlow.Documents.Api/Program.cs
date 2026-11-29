using DocFlow.Documents.Api.Consumers;
using DocFlow.Documents.Api.Persistence;
using DocFlow.Shared.Messaging;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Full connection string (with password) comes from user-secrets / env vars, never from appsettings.
var connectionString = builder.Configuration.GetConnectionString("DocumentsDb")
    ?? throw new InvalidOperationException(
        "Connection string 'DocumentsDb' is missing. Set it with dotnet user-secrets (see README).");
builder.Services.AddDbContext<DocumentsDbContext>(options => options.UseSqlServer(connectionString));

builder.Services.AddDocFlowMassTransit(builder.Configuration, x =>
    x.AddConsumer<DocumentProcessedConsumer>());

// Abstraction over "now", replaceable in tests.
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Checks tagged "ready" run on /health/ready. MassTransit registers its own bus check
// with the "ready" tag; we add SQL Server via the DbContext.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<DocumentsDbContext>(tags: ["ready"]);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();           // /openapi/v1.json
    app.MapScalarApiReference(); // /scalar: interactive API UI, dev only
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
// Liveness: the process is up, no dependency checks (a broker outage must not restart the app).
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
// Readiness: dependencies reachable, the app can take traffic. MassTransit reports a lost broker
// connection as Degraded, which maps to 200 by default; for readiness that must be 503.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
    },
});

app.Run();
