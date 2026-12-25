using System.Diagnostics;
using Planetary.Atmosphere;
using Planetary.Core;

namespace Planetary.Simulation;

public sealed record ClimateSnapshot(int Width, int Height, double Seconds, double[] SurfaceKelvin,
    double[] AirKelvin, double[] Vapour, double[] Ice, double[] Liquid, double[] Rain, double[] Evaporation,
    double RelativeWaterError, double RelativeEnergyResidual, double LastStepMilliseconds, ClimateSettings Parameters);
public sealed record ClimateCheckpoint(int Version, ClimateSettings Parameters, double Seconds,
    double[] SurfaceEnergy, double[] AirEnergy, double[] SurfaceWater, double[] Vapour,
    double InitialWater, double InitialEnergy, double ExternalEnergy);

public sealed class ClimateExperiment
{
    private readonly CoupledClimate model;
    private readonly double initialWater, initialEnergy;
    private double milliseconds;
    public ClimateExperiment(ClimateSettings settings)
    {
        model = new CoupledClimate(settings); initialWater = model.TotalWater; initialEnergy = model.TotalEnergy;
    }
    public ClimateExperiment(ClimateCheckpoint checkpoint)
    {
        if (checkpoint.Version != 1 || !double.IsFinite(checkpoint.InitialWater) || checkpoint.InitialWater < 0 ||
            !double.IsFinite(checkpoint.InitialEnergy)) throw new ArgumentException("Invalid climate checkpoint header.");
        model = new CoupledClimate(checkpoint.Parameters);
        model.Restore(checkpoint.Seconds, checkpoint.ExternalEnergy, checkpoint.SurfaceEnergy, checkpoint.AirEnergy,
            checkpoint.SurfaceWater, checkpoint.Vapour);
        initialWater = checkpoint.InitialWater; initialEnergy = checkpoint.InitialEnergy;
    }
    public ClimateCheckpoint Checkpoint() => new(1,model.Settings,model.Seconds,(double[])model.SurfaceEnergy.Clone(),
        (double[])model.AirEnergy.Clone(),(double[])model.SurfaceWater.Clone(),(double[])model.Vapour.Clone(),
        initialWater,initialEnergy,model.ExternalEnergy);
    public void Advance(double seconds)
    {
        long start = Stopwatch.GetTimestamp(); model.Advance(seconds);
        milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    public ClimateSnapshot Snapshot()
    {
        var cells = Enumerable.Range(0, model.Grid.Count).ToArray();
        return new(model.Settings.LongitudeCells, model.Settings.LatitudeCells, model.Seconds,
            cells.Select(model.SurfaceTemperature).ToArray(), cells.Select(model.AirTemperature).ToArray(),
            (double[])model.Vapour.Clone(), cells.Select(model.Ice).ToArray(),
            cells.Select(i => model.SurfaceWater[i] - model.Ice(i)).ToArray(),
            (double[])model.Precipitation.Clone(), (double[])model.Evaporation.Clone(),
            initialWater == 0 ? model.TotalWater : (model.TotalWater - initialWater) / initialWater,
            (model.TotalEnergy - initialEnergy - model.ExternalEnergy) / Math.Max(1, Math.Abs(initialEnergy)),
            milliseconds, model.Settings);
    }
}
