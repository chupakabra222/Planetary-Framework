namespace Planetary.Atmosphere;

// Isolated surface/vapour box, not a full atmosphere. Water kg/m², temperature K,
// heat capacity J/(m² K). Evaporation stores latent energy in the vapour reservoir.
public sealed class SurfaceWaterColumn
{
    public const double LatentHeat = 2.5e6;
    public const double StefanBoltzmann = 5.670374419e-8;
    public double TemperatureKelvin { get; private set; }
    public double LiquidKgPerSquareMeter { get; private set; }
    public double VapourKgPerSquareMeter { get; private set; }
    public double HeatCapacity { get; }
    public double NetExternalEnergy { get; private set; }
    public double TotalEnergy => HeatCapacity * TemperatureKelvin + LatentHeat * VapourKgPerSquareMeter;
    public double TotalWater => LiquidKgPerSquareMeter + VapourKgPerSquareMeter;

    public SurfaceWaterColumn(double temperatureKelvin, double liquid, double vapour, double heatCapacity)
    {
        if (!double.IsFinite(temperatureKelvin) || temperatureKelvin is < 150 or > 400 ||
            !double.IsFinite(liquid) || liquid < 0 || !double.IsFinite(vapour) || vapour < 0 ||
            !double.IsFinite(heatCapacity) || heatCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(temperatureKelvin));
        TemperatureKelvin = temperatureKelvin; LiquidKgPerSquareMeter = liquid;
        VapourKgPerSquareMeter = vapour; HeatCapacity = heatCapacity;
    }

    public void ExchangeWater(double requestedEvaporation, double requestedCondensation)
    {
        if (!double.IsFinite(requestedEvaporation) || requestedEvaporation < 0 ||
            !double.IsFinite(requestedCondensation) || requestedCondensation < 0)
            throw new ArgumentOutOfRangeException(nameof(requestedEvaporation));
        double evaporated = Math.Min(requestedEvaporation, Math.Min(LiquidKgPerSquareMeter,
            Math.Max(0, (TemperatureKelvin - 150) * HeatCapacity / LatentHeat)));
        double condensed = Math.Min(requestedCondensation, VapourKgPerSquareMeter + evaporated);
        double delta = evaporated - condensed;
        double nextTemperature = TemperatureKelvin - delta * LatentHeat / HeatCapacity;
        if (!double.IsFinite(nextTemperature) || nextTemperature > 400)
            throw new InvalidOperationException("Condensation exceeds column temperature validity range.");
        LiquidKgPerSquareMeter -= delta; VapourKgPerSquareMeter += delta;
        TemperatureKelvin = nextTemperature;
    }

    public void Radiate(double seconds, double incomingWattsPerSquareMeter, double emissivity, double albedo)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > 86400 ||
            !double.IsFinite(incomingWattsPerSquareMeter) || incomingWattsPerSquareMeter < 0 ||
            !double.IsFinite(emissivity) || emissivity is < 0 or > 1 ||
            !double.IsFinite(albedo) || albedo is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        // Backward Euler: C(T1-T0)=dt[(1-a)S-e sigma T1^4].
        double previous = TemperatureKelvin;
        double Residual(double t) => HeatCapacity * (t - previous) - seconds *
            ((1 - albedo) * incomingWattsPerSquareMeter - emissivity * StefanBoltzmann * Math.Pow(t, 4));
        double low = 150, high = 400;
        if (Residual(low) > 0 || Residual(high) < 0)
            throw new InvalidOperationException("Radiation step leaves temperature validity range.");
        for (int i = 0; i < 64; i++)
        {
            double mid = (low + high) / 2;
            if (Residual(mid) > 0) high = mid; else low = mid;
        }
        TemperatureKelvin = (low + high) / 2;
        NetExternalEnergy += seconds * ((1 - albedo) * incomingWattsPerSquareMeter -
            emissivity * StefanBoltzmann * Math.Pow(TemperatureKelvin, 4));
    }
}
