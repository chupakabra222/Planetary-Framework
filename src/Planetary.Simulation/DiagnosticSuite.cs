using System.Text;

namespace Planetary.Simulation;

public static class DiagnosticSuite
{
    // Runs only on copied pure data: no world mutation and no engine API.
    public static async Task<string> RunAsync(LayerCheckpoint checkpoint)
    {
        var report = new StringBuilder();
        int failures = 0;
        void Check(bool passed, string name)
        {
            report.AppendLine($"{(passed ? "PASS" : "FAIL")}: {name}");
            if (!passed) failures++;
        }
        try
        {
            string roundtrip = CheckpointDiagnostics.ValidateRoundtrip(checkpoint);
            Check(roundtrip.StartsWith("PASS"), "Captured checkpoint: " + roundtrip);
            var reference = new LayerExperiment(checkpoint);
            reference.Advance(3600);
            var state = reference.Snapshot();
            Check(state.Seconds == checkpoint.Seconds + 3600, "One physical hour advances time");
            Check(state.Values.All(double.IsFinite) && state.East.All(double.IsFinite) && state.North.All(double.IsFinite),
                "Calculated height and velocity fields are finite");
            Check(Math.Abs(state.RelativeMassError) < 1e-10, $"Relative mass error {state.RelativeMassError:E6}");
            report.AppendLine($"INFO: Energy proxy drift {state.RelativeEnergyError:E6}; not a full energy conservation proof.");
            report.AppendLine($"INFO: Hour cost {state.LastStepMilliseconds:F3} ms; substeps {state.Substeps}; not game TPS.");
            var saved = reference.Checkpoint();
            roundtrip = CheckpointDiagnostics.ValidateRoundtrip(saved);
            Check(roundtrip.StartsWith("PASS"), "After one hour: " + roundtrip);
            var restored = new LayerExperiment(CheckpointCodec.Deserialize(CheckpointCodec.Serialize(saved)));
            reference.Advance(900); restored.Advance(900);
            Check(reference.Checkpoint().State.SequenceEqual(restored.Checkpoint().State),
                "Restored continuation matches all solver field values exactly");
            Check(reference.Checkpoint().Seconds == restored.Checkpoint().Seconds,
                "Restored continuation matches physical time exactly");
            await using (var worker = new SimulationWorker(new LayerExperiment(checkpoint), 1))
            {
                bool accepted = worker.TryAdvance(3600, out var completion);
                Check(accepted, "Background worker accepts hour");
                if (accepted)
                {
                    await completion!.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                    Check(worker.Failure == null && worker.Checkpoint().State.SequenceEqual(saved.State) &&
                        worker.Checkpoint().Seconds == saved.Seconds, "Worker matches synchronous calculation");
                    var copy = worker.Checkpoint(); copy.State[0] = double.NaN;
                    Check(double.IsFinite(worker.Checkpoint().State[0]), "Checkpoint copy cannot mutate worker");
                    Check(worker.TryAdvance(900, out _), "Worker accepts pending continuation before shutdown");
                }
                await worker.DisposeAsync().ConfigureAwait(false);
                Check(worker.Checkpoint().State.SequenceEqual(reference.Checkpoint().State) &&
                    worker.Checkpoint().Seconds == reference.Checkpoint().Seconds, "Shutdown drains accepted continuation");
                Check(!worker.TryAdvance(1, out _), "Stopped worker rejects new time");
            }
        }
        catch (Exception error) { failures++; report.AppendLine($"FAIL: Exception: {error}"); }
        report.AppendLine($"RESULT: {(failures == 0 ? "PASS" : "FAIL")}; failures={failures}");
        report.AppendLine("NOT TESTED: real Scribe save/load, world teardown Harmony hook, sustained TPS, climate physics.");
        report.AppendLine("Tests used a copy of the completed world checkpoint; live simulation was not advanced or paused by this command.");
        return report.ToString();
    }
}
