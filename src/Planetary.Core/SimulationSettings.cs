namespace Planetary.Core;

// A passive-tracer benchmark, not a calibrated planet or atmosphere.
public sealed record SimulationSettings(
    int LongitudeCells = 96,
    int LatitudeCells = 48,
    double RadiusMeters = 6_371_000,
    double RotationPeriodSeconds = 86_400)
{
    public void Validate()
    {
        if (LongitudeCells is < 8 or > 256 || LatitudeCells is < 4 or > 128)
            throw new ArgumentOutOfRangeException(nameof(LongitudeCells));
        if (!double.IsFinite(RadiusMeters) || RadiusMeters <= 0 ||
            !double.IsFinite(RotationPeriodSeconds) || RotationPeriodSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(RadiusMeters));
    }
}
