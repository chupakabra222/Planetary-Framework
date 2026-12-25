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
