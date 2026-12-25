using System.Diagnostics;
using Planetary.Core;
using Planetary.Numerics;

namespace Planetary.Simulation;

public sealed record LayerSnapshot(int Width, int Height, double[] Values, double[] East, double[] North,
    double Seconds, double RelativeMassError, double RelativeEnergyError,
    double Minimum, double Maximum, double MaximumSpeed, double LastStepMilliseconds,
    int Substeps, LayerSettings Parameters);

public sealed class LayerExperiment
{
    private readonly LinearRotatingLayer solver;
    private readonly double initialVolume, initialEnergy;
    private double seconds, milliseconds;
    private int substeps;
    public LayerExperiment(LayerSettings settings)
    {
        solver = new LinearRotatingLayer(new SphericalGrid(new SimulationSettings(64, 32)), settings);
        initialVolume = Volume(); initialEnergy = solver.Energy();
    }
    public LayerExperiment(LayerCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (checkpoint.Version != 1 || !double.IsFinite(checkpoint.Seconds) || checkpoint.Seconds < 0 ||
            !double.IsFinite(checkpoint.InitialVolume) || checkpoint.InitialVolume <= 0 ||
            !double.IsFinite(checkpoint.InitialEnergy) || checkpoint.InitialEnergy < 0)
            throw new ArgumentException("Unsupported or invalid checkpoint.");
        solver = new LinearRotatingLayer(new SphericalGrid(new SimulationSettings(64, 32)), checkpoint.Parameters);
        if (checkpoint.State == null || checkpoint.State.Length != solver.State.Length || checkpoint.State.Any(v => !double.IsFinite(v)))
            throw new ArgumentException("Invalid checkpoint field.");
        Array.Copy(checkpoint.State, solver.State, solver.State.Length);
        int n = solver.Grid.Count, width = solver.Grid.Settings.LongitudeCells;
        if (solver.State.Skip(2 * n).Take(width).Any(v => v != 0) || solver.State.TakeLast(width).Any(v => v != 0))
            throw new ArgumentException("Checkpoint violates polar boundary condition.");
        seconds = checkpoint.Seconds; initialVolume = checkpoint.InitialVolume; initialEnergy = checkpoint.InitialEnergy;
    }
    public LayerCheckpoint Checkpoint() => new(1, solver.Settings, seconds,
        (double[])solver.State.Clone(), initialVolume, initialEnergy);
    private double Volume() => (solver.State.Take(solver.Grid.Count).Sum() +
        solver.Grid.Count * solver.Settings.DepthMeters) * solver.Grid.CellAreaSquareMeters;
    public void Advance(double dt)
    {
        long start = Stopwatch.GetTimestamp();
        substeps = solver.Advance(dt); seconds += dt;
        milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    public LayerSnapshot Snapshot()
    {
        var values = solver.State.Take(solver.Grid.Count).ToArray();
        var (east, north) = solver.CenterVelocities();
        double speed = east.Select((u, i) => Math.Sqrt(u * u + north[i] * north[i])).Max();
        return new(solver.Grid.Settings.LongitudeCells, solver.Grid.Settings.LatitudeCells,
            values, east, north, seconds, (Volume() - initialVolume) / initialVolume,
            initialEnergy == 0 ? 0 : (solver.Energy() - initialEnergy) / initialEnergy,
            values.Min(), values.Max(), speed, milliseconds, substeps, solver.Settings);
    }
}
