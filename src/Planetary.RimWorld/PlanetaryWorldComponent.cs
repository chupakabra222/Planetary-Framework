using System.Text.Json;
using Planetary.Core;
using Planetary.Simulation;
using RimWorld.Planet;
using Verse;

namespace Planetary.RimWorld;

// Experimental diagnostic bridge. No temperature, biome, pawn or weather mutations.
public sealed class PlanetaryWorldComponent(World world) : WorldComponent(world)
{
    private SimulationWorker? worker;
    private string checkpointJson = "";
    private double targetSeconds;
    private double submittedSeconds;
    private bool failed;
    public double LagSeconds => Math.Max(0, targetSeconds - (worker?.Snapshot().Seconds ?? 0));

    public override void FinalizeInit(bool fromLoad)
    {
        base.FinalizeInit(fromLoad);
        var definitions = DefDatabase<PlanetarySimulationDef>.AllDefsListForReading
            .Where(d => d.enableDiagnosticLayer).ToArray();
        if (definitions.Length == 0) return;
        if (definitions.Length != 1)
        { Log.Error("Planetary: exactly one diagnostic simulation definition is supported."); failed = true; return; }
        try
        {
            var experiment = string.IsNullOrEmpty(checkpointJson) ? new LayerExperiment(definitions[0].Parameters()) :
                new LayerExperiment(JsonSerializer.Deserialize<LayerCheckpoint>(checkpointJson) ??
                    throw new ArgumentException("Missing checkpoint."));
            worker = new SimulationWorker(experiment);
            submittedSeconds = experiment.Snapshot().Seconds;
            targetSeconds = Math.Max(targetSeconds, submittedSeconds);
        }
        catch (Exception error) { Log.Error($"Planetary diagnostic initialization failed: {error}"); failed = true; }
    }

    public override void WorldComponentTick()
    {
        if (worker == null || failed) return;
        targetSeconds += PhysicalClock.SecondsPerGameTick;
        if (worker.Failure != null)
        { Log.Error($"Planetary diagnostic solver failed: {worker.Failure}"); failed = true; return; }
        double unsubmitted = targetSeconds - submittedSeconds;
        if (unsubmitted < 360) return;
        double interval = Math.Min(3600, unsubmitted);
        if (worker.TryAdvance(interval, out _)) submittedSeconds += interval;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        // Saving reads a completed checkpoint without waiting for numerical work.
        // targetSeconds includes pending time, which is recalculated after loading.
        if (Scribe.mode == LoadSaveMode.Saving && worker != null)
            checkpointJson = JsonSerializer.Serialize(worker.Checkpoint());
        Scribe_Values.Look(ref checkpointJson, "planetaryDiagnosticCheckpoint", "");
        Scribe_Values.Look(ref targetSeconds, "planetaryTargetPhysicalSeconds", 0.0);
    }

    // Must be wired to actual world teardown before this bridge is released.
    public ValueTask StopAsync() => worker?.DisposeAsync() ?? ValueTask.CompletedTask;
}
