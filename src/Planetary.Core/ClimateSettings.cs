namespace Planetary.Core;

public sealed record ClimateSettings(int LongitudeCells = 48, int LatitudeCells = 24,
    double SolarFlux = 1361, double AtmosphericEmissivity = 0.78,
    double SurfaceHeatCapacity = 2e7, double AtmosphericHeatCapacity = 1e7,
    double InitialTemperature = 280, double WaterKgPerSquareMeter = 100,
    double HorizontalDiffusivity = 1e5, double BulkExchangeMetersPerSecond = 0.003,
    double SensibleExchangeWattsPerSquareMeterKelvin = 8, double RotationHours = 24)
{
    public void Validate()
    {
        new SimulationSettings(LongitudeCells, LatitudeCells).Validate();
        if (LongitudeCells > 192 || LatitudeCells > 96) throw new ArgumentOutOfRangeException(nameof(ClimateSettings));
        if (!double.IsFinite(SolarFlux) || SolarFlux is < 0 or > 3000 ||
            !double.IsFinite(AtmosphericEmissivity) || AtmosphericEmissivity is < 0 or > 1 ||
            !double.IsFinite(SurfaceHeatCapacity) || SurfaceHeatCapacity is < 1e6 or > 1e9 ||
            !double.IsFinite(AtmosphericHeatCapacity) || AtmosphericHeatCapacity is < 1e6 or > 1e8 ||
            !double.IsFinite(InitialTemperature) || InitialTemperature is < 200 or > 330 ||
            !double.IsFinite(WaterKgPerSquareMeter) || WaterKgPerSquareMeter is < 0 or > 10000 ||
            !double.IsFinite(HorizontalDiffusivity) || HorizontalDiffusivity is < 0 or > 1e6 ||
            !double.IsFinite(BulkExchangeMetersPerSecond) || BulkExchangeMetersPerSecond is < 0 or > 0.03 ||
            !double.IsFinite(SensibleExchangeWattsPerSquareMeterKelvin) || SensibleExchangeWattsPerSquareMeterKelvin is < 0 or > 50 ||
            !double.IsFinite(RotationHours) || RotationHours is < 4 or > 240)
            throw new ArgumentOutOfRangeException(nameof(ClimateSettings));
    }
}
