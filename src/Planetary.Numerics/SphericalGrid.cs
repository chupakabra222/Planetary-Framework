using Planetary.Core;

namespace Planetary.Numerics;

// Finite-volume cells uniform in longitude and sin(latitude): equal surface area.
public sealed class SphericalGrid
{
    public SimulationSettings Settings { get; }
    public int Count => Settings.LongitudeCells * Settings.LatitudeCells;
    public double CellAreaSquareMeters { get; }
    public double LongitudeWidth => 2 * Math.PI / Settings.LongitudeCells;

    public SphericalGrid(SimulationSettings settings)
    {
        settings.Validate();
        Settings = settings;
        CellAreaSquareMeters = 4 * Math.PI * settings.RadiusMeters * settings.RadiusMeters / Count;
    }

    public (double Longitude, double Latitude) Center(int index)
    {
        int x = index % Settings.LongitudeCells;
        int y = index / Settings.LongitudeCells;
        return (-Math.PI + (x + 0.5) * LongitudeWidth,
            Math.Asin(-1 + 2.0 * (y + 0.5) / Settings.LatitudeCells));
    }
}
