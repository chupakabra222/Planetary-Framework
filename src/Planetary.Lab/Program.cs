using Planetary.Core;
using Planetary.Simulation;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var gate = new object();
var experiment = new TransportExperiment(new SimulationSettings());
var layer = new LayerExperiment(new LayerSettings());
var worker = new SimulationWorker(new LayerExperiment(new LayerSettings()));
var climate = new ClimateWorker(new ClimateSettings());
app.MapGet("/api/climate/state", () => new { State = climate.Snapshot(), climate.Pending, Error = climate.Failure?.Message });
app.MapPost("/api/climate/step", (StepRequest request) =>
{
    if (!double.IsFinite(request.Seconds) || request.Seconds <= 0 || request.Seconds > 86400)
        return Results.BadRequest("Invalid physical time.");
    lock (gate) return climate.TryAdvance(request.Seconds) ? Results.Accepted("/api/climate/state") : Results.Conflict("Retain time and retry; inspect solver error.");
});
app.MapPost("/api/climate/reset", async (ClimateSettings settings) =>
{
    try { settings.Validate(); } catch (ArgumentOutOfRangeException) { return Results.BadRequest("Invalid climate settings."); }
    ClimateWorker old;
    lock (gate) { old = climate; climate = new ClimateWorker(settings); }
    await old.DisposeAsync();
    return Results.Ok();
});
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
app.MapGet("/api/layer/state", () => { lock (gate) return layer.Snapshot(); });
app.MapPost("/api/layer/step", (StepRequest request) =>
{
    if (!double.IsFinite(request.Seconds) || request.Seconds <= 0 || request.Seconds > 86400)
        return Results.BadRequest("Invalid physical time step.");
    lock (gate) { layer.Advance(request.Seconds); return Results.Ok(layer.Snapshot()); }
});
app.MapPost("/api/layer/reset", (LayerSettings settings) =>
{
    try { settings.Validate(); }
    catch (ArgumentOutOfRangeException) { return Results.BadRequest("Invalid layer parameters."); }
    lock (gate) { layer = new LayerExperiment(settings); return Results.Ok(layer.Snapshot()); }
});
app.MapGet("/api/worker/state", () => new { State = worker.Snapshot(), worker.PendingCommands, worker.LagSeconds,
    Error = worker.Failure?.Message });
app.MapPost("/api/worker/step", (StepRequest request) =>
{
    if (!double.IsFinite(request.Seconds) || request.Seconds <= 0 || request.Seconds > 86400)
        return Results.BadRequest("Invalid physical time step.");
    return worker.TryAdvance(request.Seconds, out _) ? Results.Accepted("/api/worker/state") :
        Results.Conflict("Worker busy or failed; retain unsubmitted time and retry.");
});
app.MapGet("/api/layer/checkpoint", () => { lock (gate) return layer.Checkpoint(); });
app.MapPost("/api/layer/restore", (LayerCheckpoint checkpoint) =>
{
    try
    {
        var restored = new LayerExperiment(checkpoint);
        lock (gate) { layer = restored; return Results.Ok(layer.Snapshot()); }
    }
    catch (ArgumentException) { return Results.BadRequest("Invalid checkpoint."); }
});
app.Lifetime.ApplicationStopped.Register(() => worker.DisposeAsync().AsTask().GetAwaiter().GetResult());
app.Lifetime.ApplicationStopped.Register(() => climate.DisposeAsync().AsTask().GetAwaiter().GetResult());
app.Run();

public sealed record StepRequest(double Seconds);
