using Planetary.Numerics;

namespace Planetary.Atmosphere;

// Surface-column tracer loading in kg/m²; not an atmospheric concentration or cloud model.
public static class PassiveTracer
{
    public static double[] InitialField(SphericalGrid grid)
    {
        var values = new double[grid.Count];
        for (int i = 0; i < values.Length; i++)
        {
            var (lon, lat) = grid.Center(i);
            double cosDistance = Math.Cos(lat) * Math.Cos(lon);
            values[i] = Math.Exp((cosDistance - 1) / 0.035);
        }
        return values;
    }

    public static double Mass(double[] field, SphericalGrid grid) => field.Sum() * grid.CellAreaSquareMeters;
}
