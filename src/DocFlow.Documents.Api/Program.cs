using DocFlow.Documents.Api.Persistence;
using DocFlow.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Full connection string (with password) comes from user-secrets / env vars, never from appsettings.
var connectionString = builder.Configuration.GetConnectionString("DocumentsDb")
    ?? throw new InvalidOperationException(
        "Connection string 'DocumentsDb' is missing. Set it with dotnet user-secrets (see README).");
builder.Services.AddDbContext<DocumentsDbContext>(options => options.UseSqlServer(connectionString));

builder.Services.AddDocFlowMassTransit(builder.Configuration, _ => { });

// Abstraction over "now", replaceable in tests.
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Liveness only for now: answers "is the process up". Dependency checks
// (SQL Server, RabbitMQ, Kafka) are added when the app starts using them.
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();           // /openapi/v1.json
    app.MapScalarApiReference(); // /scalar: interactive API UI, dev only
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
