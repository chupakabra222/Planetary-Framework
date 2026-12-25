using Planetary.Core;
using Planetary.Numerics;

namespace Planetary.Atmosphere;

// Grey one-layer atmosphere + enthalpy surface on equal-area sphere.
// Horizontal diffusion is a declared unresolved-transport closure, NOT wind dynamics.
// All stores/fluxes are per m². Water reference is liquid at 273.15 K.
public sealed class CoupledClimate
{
    public const double FreezingKelvin = 273.15, FusionHeat = 334000, VaporizationHeat = 2.5e6;
    public const double Sigma = 5.670374419e-8;
    public SphericalGrid Grid { get; }
    public ClimateSettings Settings { get; }
    public double[] SurfaceEnergy { get; }
    public double[] AirEnergy { get; }
    public double[] SurfaceWater { get; }
    public double[] Vapour { get; }
    public double[] Precipitation { get; }
    public double[] Evaporation { get; }
    public double Seconds { get; private set; }
    public double ExternalEnergy { get; private set; }
    private readonly List<(int A, int B, double Conductance)> edges = [];
    private readonly double[] deltaWater, deltaAir, deltaSurface;
    public CoupledClimate(ClimateSettings settings)
    {
        settings.Validate(); Settings = settings;
        Grid = new SphericalGrid(new SimulationSettings(settings.LongitudeCells, settings.LatitudeCells));
        int n = Grid.Count;
        SurfaceEnergy = new double[n]; AirEnergy = new double[n]; SurfaceWater = new double[n]; Vapour = new double[n];
        Precipitation = new double[n]; Evaporation = new double[n];
        deltaWater = new double[n]; deltaAir = new double[n]; deltaSurface = new double[n];
        for (int i = 0; i < n; i++)
        {
            SurfaceWater[i] = settings.WaterKgPerSquareMeter;
            SurfaceEnergy[i] = settings.SurfaceHeatCapacity * (settings.InitialTemperature - FreezingKelvin) -
                (settings.InitialTemperature < FreezingKelvin ? FusionHeat * SurfaceWater[i] : 0);
            AirEnergy[i] = settings.AtmosphericHeatCapacity * (settings.InitialTemperature - FreezingKelvin);
        }
        int w = settings.LongitudeCells, h = settings.LatitudeCells;
        double r = Grid.Settings.RadiusMeters;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            double lat = Grid.Center(i).Latitude;
            double meridian = r * (Math.Asin(-1 + 2.0 * (y + 1) / h) - Math.Asin(-1 + 2.0 * y / h));
            double distance = r * Math.Cos(lat) * Grid.LongitudeWidth;
            edges.Add((i, y * w + (x + 1) % w, meridian / distance / Grid.CellAreaSquareMeters));
            if (y + 1 < h)
            {
                double boundary = Math.Asin(-1 + 2.0 * (y + 1) / h);
                double length = r * Math.Cos(boundary) * Grid.LongitudeWidth;
                distance = r * (Grid.Center(i + w).Latitude - lat);
                edges.Add((i, i + w, length / distance / Grid.CellAreaSquareMeters));
            }
        }
    }
    public double SurfaceTemperature(int i)
    {
        double e = SurfaceEnergy[i], freeze = FusionHeat * SurfaceWater[i];
        return e > 0 ? FreezingKelvin + e / Settings.SurfaceHeatCapacity :
            e < -freeze ? FreezingKelvin + (e + freeze) / Settings.SurfaceHeatCapacity : FreezingKelvin;
    }
    public double Ice(int i) => Math.Clamp(-SurfaceEnergy[i] / FusionHeat, 0, SurfaceWater[i]);
    public double AirTemperature(int i) => FreezingKelvin + (AirEnergy[i] - VaporizationHeat * Vapour[i]) / Settings.AtmosphericHeatCapacity;
    public double TotalWater => (SurfaceWater.Sum() + Vapour.Sum()) * Grid.CellAreaSquareMeters;
    public double TotalEnergy => (SurfaceEnergy.Sum() + AirEnergy.Sum()) * Grid.CellAreaSquareMeters;
    public void Restore(double seconds, double externalEnergy, double[] surface, double[] air, double[] water, double[] vapour)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || !double.IsFinite(externalEnergy) ||
            new[] { surface, air, water, vapour }.Any(a => a == null || a.Length != Grid.Count || a.Any(v => !double.IsFinite(v))))
            throw new ArgumentException("Invalid climate checkpoint.");
        surface.CopyTo(SurfaceEnergy,0); air.CopyTo(AirEnergy,0); water.CopyTo(SurfaceWater,0); vapour.CopyTo(Vapour,0);
        Seconds = seconds; ExternalEnergy = externalEnergy; ValidateState();
    }

    // Tetens saturation over liquid, one well-mixed 2000 m moisture column.
    public static double SaturationColumn(double kelvin)
    {
        double celsius = kelvin - FreezingKelvin;
        double pressure = 610.94 * Math.Exp(17.625 * celsius / (celsius + 243.04));
        return pressure / (461.5 * kelvin) * 2000;
    }
    public int Advance(double seconds, double maximumStepSeconds = 60)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > 86400) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!double.IsFinite(maximumStepSeconds) || maximumStepSeconds <= 0 || maximumStepSeconds > 60)
            throw new ArgumentOutOfRangeException(nameof(maximumStepSeconds));
        double maximumRate = 0;
        var rates = new double[Grid.Count];
        foreach (var (a,b,c) in edges) { rates[a] += c * Settings.HorizontalDiffusivity; rates[b] += c * Settings.HorizontalDiffusivity; }
        foreach (double rate in rates) maximumRate = Math.Max(maximumRate, rate);
        double maxStep = maximumRate == 0 ? maximumStepSeconds : Math.Min(maximumStepSeconds, 0.45 / maximumRate);
        int steps = (int)Math.Ceiling(seconds / maxStep);
        double dt = seconds / steps;
        Array.Clear(Precipitation); Array.Clear(Evaporation);
        for (int step = 0; step < steps; step++)
        {
            Diffuse(dt);
            for (int i = 0; i < Grid.Count; i++) Exchange(i, dt, Seconds + dt / 2);
            Seconds += dt;
            ValidateState();
        }
        return steps;
    }
    private void Diffuse(double dt)
    {
        Array.Clear(deltaWater); Array.Clear(deltaAir); Array.Clear(deltaSurface);
        foreach (var (a,b,c) in edges)
        {
            double factor = dt * c * Settings.HorizontalDiffusivity;
            double water = factor * (Vapour[b] - Vapour[a]);
            double heat = factor * Settings.AtmosphericHeatCapacity * (AirTemperature(b) - AirTemperature(a)) + VaporizationHeat * water;
            double surface = factor * Settings.SurfaceHeatCapacity * (SurfaceTemperature(b) - SurfaceTemperature(a));
            deltaWater[a] += water; deltaWater[b] -= water;
            deltaAir[a] += heat; deltaAir[b] -= heat;
            deltaSurface[a] += surface; deltaSurface[b] -= surface;
        }
        for (int i = 0; i < Grid.Count; i++)
        { Vapour[i] += deltaWater[i]; AirEnergy[i] += deltaAir[i]; SurfaceEnergy[i] += deltaSurface[i]; }
    }
    private void Exchange(int i, double dt, double time)
    {
        double ts = SurfaceTemperature(i), ta = AirTemperature(i);
        var (lon,lat) = Grid.Center(i);
        double sun = Math.Max(0, Math.Cos(lat) * Math.Cos(lon - 2 * Math.PI * time / (Settings.RotationHours * 3600)));
        double iceFraction = SurfaceWater[i] == 0 ? 0 : Ice(i) / SurfaceWater[i];
        double albedo = 0.25 + 0.35 * iceFraction;
        double solar = (1 - albedo) * Settings.SolarFlux * sun;
        double surfaceIr = Sigma * Math.Pow(ts,4), airIr = Settings.AtmosphericEmissivity * Sigma * Math.Pow(ta,4);
        double sensible = Settings.SensibleExchangeWattsPerSquareMeterKelvin * (ts - ta);
        double surfaceFlux = solar + airIr - surfaceIr - sensible;
        double airFlux = Settings.AtmosphericEmissivity * surfaceIr - 2 * airIr + sensible;
        SurfaceEnergy[i] += dt * surfaceFlux; AirEnergy[i] += dt * airFlux;
        ExternalEnergy += dt * (solar - (1 - Settings.AtmosphericEmissivity) * surfaceIr - airIr) * Grid.CellAreaSquareMeters;

        // Bulk evaporation requires liquid, undersaturation and energy above 150 K.
        double evaporation = Math.Max(0, SaturationColumn(ts) - Vapour[i]) * Settings.BulkExchangeMetersPerSecond / 2000 * dt;
        evaporation = Math.Min(evaporation, SurfaceWater[i] - Ice(i));
        double availableEnergy = Math.Max(0, SurfaceEnergy[i] + FusionHeat * SurfaceWater[i] + Settings.SurfaceHeatCapacity * (FreezingKelvin - 150));
        evaporation = Math.Min(evaporation, availableEnergy / (VaporizationHeat + FusionHeat));
        SurfaceWater[i] -= evaporation; Vapour[i] += evaporation;
        SurfaceEnergy[i] -= evaporation * VaporizationHeat; AirEnergy[i] += evaporation * VaporizationHeat;
        Evaporation[i] += evaporation;

        // Condensation is solved with latent warming: V1 <= Vsat(T1).
        double initialVapour = Vapour[i], airTemperature = AirTemperature(i);
        if (initialVapour > SaturationColumn(airTemperature))
        {
            double low = 0, high = initialVapour;
            for (int k = 0; k < 48; k++)
            {
                double condensed = (low + high) / 2;
                double residual = initialVapour - condensed - SaturationColumn(airTemperature + VaporizationHeat * condensed / Settings.AtmosphericHeatCapacity);
                if (residual > 0) low = condensed; else high = condensed;
            }
            double rain = (low + high) / 2;
            Vapour[i] -= rain; SurfaceWater[i] += rain; Precipitation[i] += rain;
            // Air total enthalpy unchanged: removed latent store warms air.
            // Rain liquid enters surface at reference temperature (declared approximation).
        }
    }
    public void ValidateState()
    {
        for (int i = 0; i < Grid.Count; i++)
            if (!double.IsFinite(SurfaceEnergy[i]) || !double.IsFinite(AirEnergy[i]) || !double.IsFinite(Vapour[i]) ||
                !double.IsFinite(SurfaceWater[i]) || SurfaceWater[i] < 0 || Vapour[i] < 0 ||
                SurfaceTemperature(i) is < 150 or > 400 || AirTemperature(i) is < 150 or > 400)
                throw new InvalidOperationException($"Climate outside validity domain at cell {i}; no clipping applied.");
    }
}
