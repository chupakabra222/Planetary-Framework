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
    private bool diagnosticPaused;
    public double LagSeconds => Math.Max(0, targetSeconds - (worker?.Snapshot().Seconds ?? 0));
    public string DiagnosticReport()
    {
        var s = worker?.Snapshot();
        return s == null ? "Planetary: worker inactive. Check diagnostic Def and initialization errors." :
            $"Planetary Diagnostic 0.3\nPhysical seconds: {s.Seconds:F2}\nTarget seconds: {targetSeconds:F2}\n" +
            $"Lag: {Math.Max(0, targetSeconds - s.Seconds):F2} s\nPending: {worker!.PendingCommands}\n" +
            $"Paused: {diagnosticPaused}\nMass error: {s.RelativeMassError:E4}\nEnergy drift: {s.RelativeEnergyError:E4}\n" +
            $"Height range: {s.Minimum:F6} .. {s.Maximum:F6} m\nMax speed: {s.MaximumSpeed:F6} m/s\n" +
            $"Step cost: {s.LastStepMilliseconds:F3} ms\nFailure: {worker.Failure?.Message ?? "none"}";
    }
    public void ToggleDiagnosticPause() => diagnosticPaused = !diagnosticPaused;
    public void RequestDiagnosticHour() { if (worker != null && !failed) targetSeconds += 3600; }
    public string ValidateCheckpoint()
    {
        if (worker == null) return "Planetary: worker inactive.";
        try
        {
            var saved = worker.Checkpoint();
            var restored = new LayerExperiment(JsonSerializer.Deserialize<LayerCheckpoint>(JsonSerializer.Serialize(saved))!);
            var actual = restored.Checkpoint();
            return saved.State.SequenceEqual(actual.State) && saved.Seconds == actual.Seconds ?
                $"Planetary: checkpoint roundtrip PASS at {saved.Seconds:F2} s. This is not an actual Scribe/load test." :
                "Planetary: checkpoint roundtrip FAIL.";
        }
        catch (Exception error) { return $"Planetary: checkpoint roundtrip failed: {error}"; }
    }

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
        if (!diagnosticPaused) targetSeconds += PhysicalClock.SecondsPerGameTick;
        if (worker.Failure != null)
        { Log.Error($"Planetary diagnostic solver failed: {worker.Failure}"); failed = true; return; }
        double unsubmitted = targetSeconds - submittedSeconds;
        if (unsubmitted < 360) return;
        double interval = Math.Min(3600, unsubmitted);
        if (worker.TryAdvance(interval, out _)) submittedSeconds += interval;
    }
    public override void WorldComponentUpdate()
    {
        // Process manually requested time while the game is paused too.
        if (worker == null || failed || worker.Failure != null) return;
        double unsubmitted = targetSeconds - submittedSeconds;
        if (unsubmitted >= 360 && worker.TryAdvance(Math.Min(3600, unsubmitted), out _))
            submittedSeconds += Math.Min(3600, unsubmitted);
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
        Scribe_Values.Look(ref diagnosticPaused, "planetaryDiagnosticPaused", false);
    }

    public ValueTask StopAsync()
    {
        var old = worker; worker = null;
        return old?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
