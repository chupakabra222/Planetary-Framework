using System.Globalization;
using System.Text.Json;

namespace Planetary.Simulation;

public static class CheckpointDiagnostics
{
    public static string ValidateRoundtrip(LayerCheckpoint saved)
    {
        try
        {
            var decoded = JsonSerializer.Deserialize<LayerCheckpoint>(JsonSerializer.Serialize(saved))
                ?? throw new ArgumentException("JSON returned null checkpoint.");
            string? difference = Compare(saved, decoded);
            if (difference != null) return $"FAIL at JSON stage: {difference}";
            var restored = new LayerExperiment(decoded).Checkpoint();
            difference = Compare(decoded, restored);
            return difference == null ? $"PASS at {Format(saved.Seconds)} s; {saved.State.Length} state values checked. Not an actual Scribe/load test." :
                $"FAIL at solver restore stage: {difference}";
        }
        catch (Exception error) { return $"FAIL with exception: {error}"; }
    }

    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string? Compare(LayerCheckpoint expected, LayerCheckpoint actual)
    {
        if (expected.Version != actual.Version) return $"Version {expected.Version} -> {actual.Version}";
        if (expected.Parameters != actual.Parameters) return $"Parameters {expected.Parameters} -> {actual.Parameters}";
        if (expected.Seconds != actual.Seconds) return $"Seconds {Format(expected.Seconds)} -> {Format(actual.Seconds)}";
        if (expected.InitialVolume != actual.InitialVolume) return $"InitialVolume {Format(expected.InitialVolume)} -> {Format(actual.InitialVolume)}";
        if (expected.InitialEnergy != actual.InitialEnergy) return $"InitialEnergy {Format(expected.InitialEnergy)} -> {Format(actual.InitialEnergy)}";
        if (actual.State == null || expected.State.Length != actual.State.Length)
            return $"State length {expected.State.Length} -> {actual.State?.Length}";
        for (int i = 0; i < expected.State.Length; i++)
            if (expected.State[i] != actual.State[i])
                return $"State[{i}] {Format(expected.State[i])} -> {Format(actual.State[i])}; " +
                    $"delta={Format(actual.State[i] - expected.State[i])}; " +
                    $"bits={BitConverter.DoubleToInt64Bits(expected.State[i]):X16} -> {BitConverter.DoubleToInt64Bits(actual.State[i]):X16}";
        return null;
    }
}
