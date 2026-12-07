using LuminoSec.Api;
using LuminoSec.Api.Ai;
using LuminoSec.Api.Cli;
using LuminoSec.Api.Features.ArchitectureReview;
using LuminoSec.Api.Rag;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiInfrastructure(builder.Configuration);
builder.Services.AddAiServices(builder.Configuration);
builder.Services.AddRagFeature(builder.Configuration);
builder.Services.AddArchitectureReviewFeature();

var app = builder.Build();

if (await CliCommands.TryRunAsync(app, args))
{
    return;
}

app.UseApiInfrastructure();
app.MapArchitectureReviewEndpoints();

app.Run();
