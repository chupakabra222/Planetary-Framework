namespace Planetary.Core;

public sealed record LayerSettings(double DepthMeters = 1000, double Gravity = 9.81,
    double RotationHours = 24, double PerturbationMeters = 20)
{
    public void Validate()
    {
        if (!double.IsFinite(DepthMeters) || DepthMeters is < 100 or > 5000 ||
            !double.IsFinite(Gravity) || Gravity is < 0.1 or > 30 ||
            !double.IsFinite(RotationHours) || RotationHours is < 0 or > 240 ||
            (RotationHours > 0 && RotationHours < 4) ||
            !double.IsFinite(PerturbationMeters) || PerturbationMeters is < 0 or > 50)
            throw new ArgumentOutOfRangeException(nameof(LayerSettings));
    }
}
