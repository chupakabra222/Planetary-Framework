using Planetary.Core;
using Planetary.Numerics;
using Planetary.Atmosphere;
using System.Diagnostics;

namespace Planetary.Simulation;

public sealed record ExperimentSnapshot(int Width, int Height, double[] Values,
    double Seconds, double MassKg, double RelativeMassError, double Minimum,
    double Maximum, double LastStepMilliseconds, double RotationPeriodSeconds);

public sealed class TransportExperiment
{
    public SphericalGrid Grid { get; }
    private readonly ZonalTransport transport;
    private double[] field;
    private readonly double initialMass;
    private double seconds;
    private double lastStepMilliseconds;

    public TransportExperiment(SimulationSettings settings)
    {
        Grid = new SphericalGrid(settings);
        transport = new ZonalTransport(Grid);
        field = PassiveTracer.InitialField(Grid);
        initialMass = PassiveTracer.Mass(field, Grid);
    }

    public void Advance(double deltaSeconds)
    {
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0 || deltaSeconds > 86_400)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
        long start = Stopwatch.GetTimestamp();
        transport.Advance(field, deltaSeconds, 2 * Math.PI / Grid.Settings.RotationPeriodSeconds);
        seconds += deltaSeconds;
        lastStepMilliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    public ExperimentSnapshot Snapshot()
    {
        double mass = PassiveTracer.Mass(field, Grid);
        return new(Grid.Settings.LongitudeCells, Grid.Settings.LatitudeCells,
            (double[])field.Clone(), seconds, mass, (mass - initialMass) / initialMass,
            field.Min(), field.Max(), lastStepMilliseconds, Grid.Settings.RotationPeriodSeconds);
    }
}
