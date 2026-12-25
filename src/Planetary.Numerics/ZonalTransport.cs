namespace Planetary.Numerics;

// Conservative first-order upwind advection under prescribed solid-body zonal flow.
// No meridional flow, momentum equations, pressure or Coriolis dynamics yet.
public sealed class ZonalTransport(SphericalGrid grid)
{
    private double[] scratch = new double[grid.Count];

    public void Advance(double[] values, double seconds, double angularSpeed)
    {
        if (values.Length != grid.Count || !double.IsFinite(seconds) || seconds < 0 ||
            !double.IsFinite(angularSpeed))
            throw new ArgumentException("Invalid transport input.");
        double courant = Math.Abs(angularSpeed) * seconds / grid.LongitudeWidth;
        if (!double.IsFinite(courant) || courant > 100_000)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        int steps = Math.Max(1, (int)Math.Ceiling(courant / 0.8));
        double c = courant / steps;
        int width = grid.Settings.LongitudeCells;
        int direction = angularSpeed >= 0 ? -1 : 1;
        for (int step = 0; step < steps; step++)
        {
            for (int y = 0; y < grid.Settings.LatitudeCells; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    int upstream = y * width + (x + direction + width) % width;
                    scratch[i] = values[i] + c * (values[upstream] - values[i]);
                }
            Array.Copy(scratch, values, values.Length);
        }
    }
}
