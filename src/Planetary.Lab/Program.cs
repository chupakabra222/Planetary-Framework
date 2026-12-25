using Planetary.Core;
using Planetary.Simulation;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var gate = new object();
var experiment = new TransportExperiment(new SimulationSettings());
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/state", () => { lock (gate) return experiment.Snapshot(); });
app.MapPost("/api/step", (StepRequest request) =>
{
    if (!double.IsFinite(request.Seconds) || request.Seconds <= 0 || request.Seconds > 86_400)
        return Results.BadRequest("Step must be in (0, 86400] physical seconds.");
    lock (gate)
    {
        experiment.Advance(request.Seconds);
        return Results.Ok(experiment.Snapshot());
    }
});
app.MapPost("/api/reset", () =>
{
    lock (gate)
    {
        experiment = new TransportExperiment(new SimulationSettings());
        return experiment.Snapshot();
    }
});
app.Run();

public sealed record StepRequest(double Seconds);
