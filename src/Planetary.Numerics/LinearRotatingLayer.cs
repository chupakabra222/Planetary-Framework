using Planetary.Core;

namespace Planetary.Numerics;

// Linear shallow-water equations about a resting layer of constant depth H:
// eta_t = -H div(u), u_t = -g grad(eta) - f k×u.
// Staggered longitude / sin(latitude) finite-volume grid; periodic longitude,
// zero meridional flux at the two polar boundaries (zero-length faces).
// This is a wave benchmark, not nonlinear atmospheric circulation.
public sealed class LinearRotatingLayer
{
    public SphericalGrid Grid { get; }
    public LayerSettings Settings { get; }
    public double[] State { get; }
    public double MaximumStepSeconds { get; }
    private readonly int n, width, height;
    private readonly double[] zonalDistance, meridianFace, northDistance, coriolis;
    private readonly double[] k1, k2, k3, k4, work;

    public LinearRotatingLayer(SphericalGrid grid, LayerSettings settings)
    {
        settings.Validate();
        Grid = grid; Settings = settings;
        n = grid.Count; width = grid.Settings.LongitudeCells; height = grid.Settings.LatitudeCells;
        // eta[n], eastward face velocity[n], northward face velocity[(height+1)*width].
        State = new double[3 * n + width];
        k1 = new double[State.Length]; k2 = new double[State.Length];
        k3 = new double[State.Length]; k4 = new double[State.Length]; work = new double[State.Length];
        zonalDistance = new double[height]; meridianFace = new double[height];
        northDistance = new double[height + 1]; coriolis = new double[height];
        double r = grid.Settings.RadiusMeters;
        double omega = settings.RotationHours == 0 ? 0 : 2 * Math.PI / (settings.RotationHours * 3600);
        double minimumDistance = double.PositiveInfinity;
        for (int y = 0; y < height; y++)
        {
            double lat = grid.Center(y * width).Latitude;
            double south = Math.Asin(-1 + 2.0 * y / height);
            double north = Math.Asin(-1 + 2.0 * (y + 1) / height);
            zonalDistance[y] = r * Math.Cos(lat) * grid.LongitudeWidth;
            meridianFace[y] = r * (north - south);
            coriolis[y] = 2 * omega * Math.Sin(lat);
            minimumDistance = Math.Min(minimumDistance, zonalDistance[y]);
            if (y > 0)
            {
                northDistance[y] = r * (lat - grid.Center((y - 1) * width).Latitude);
                minimumDistance = Math.Min(minimumDistance, northDistance[y]);
            }
        }
        MaximumStepSeconds = Math.Min(0.2 * minimumDistance / Math.Sqrt(settings.Gravity * settings.DepthMeters),
            omega == 0 ? double.PositiveInfinity : 0.2 / (2 * omega));
        for (int i = 0; i < n; i++)
        {
            var (lon, lat) = grid.Center(i);
            double cosDistance = Math.Sin(lat) * Math.Sin(Math.PI / 6) +
                Math.Cos(lat) * Math.Cos(Math.PI / 6) * Math.Cos(lon);
            State[i] = settings.PerturbationMeters * Math.Exp((cosDistance - 1) / 0.035);
        }
    }

    private int Cell(int x, int y) => y * width + (x + width) % width;
    private int U(int x, int y) => n + Cell(x, y);
    private int V(int x, int boundary) => 2 * n + boundary * width + (x + width) % width;

    private void Derivative(double[] s, double[] d)
    {
        Array.Clear(d);
        double r = Grid.Settings.RadiusMeters, dl = Grid.LongitudeWidth;
        for (int y = 0; y < height; y++)
        {
            double southLength = r * Math.Sqrt(Math.Max(0, 1 - Math.Pow(-1 + 2.0 * y / height, 2))) * dl;
            double northLength = r * Math.Sqrt(Math.Max(0, 1 - Math.Pow(-1 + 2.0 * (y + 1) / height, 2))) * dl;
            for (int x = 0; x < width; x++)
            {
                int i = Cell(x, y);
                double flux = meridianFace[y] * (s[U(x, y)] - s[U(x - 1, y)]) +
                    northLength * s[V(x, y + 1)] - southLength * s[V(x, y)];
                d[i] = -Settings.DepthMeters * flux / Grid.CellAreaSquareMeters;
                double vAtU = (s[V(x, y)] + s[V(x + 1, y)] + s[V(x, y + 1)] + s[V(x + 1, y + 1)]) / 4;
                d[U(x, y)] = -Settings.Gravity * (s[Cell(x + 1, y)] - s[i]) / zonalDistance[y] + coriolis[y] * vAtU;
                if (y > 0)
                {
                    double fu = (coriolis[y - 1] * (s[U(x, y - 1)] + s[U(x - 1, y - 1)]) +
                        coriolis[y] * (s[U(x, y)] + s[U(x - 1, y)])) / 4;
                    d[V(x, y)] = -Settings.Gravity * (s[i] - s[Cell(x, y - 1)]) / northDistance[y] - fu;
                }
            }
        }
    }

    public int Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || seconds > 86400)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        int steps = (int)Math.Ceiling(seconds / MaximumStepSeconds);
        double dt = seconds / steps;
        for (int step = 0; step < steps; step++)
        {
            Derivative(State, k1);
            Stage(k1, dt / 2); Derivative(work, k2);
            Stage(k2, dt / 2); Derivative(work, k3);
            Stage(k3, dt); Derivative(work, k4);
            for (int i = 0; i < State.Length; i++)
                State[i] += dt / 6 * (k1[i] + 2 * k2[i] + 2 * k3[i] + k4[i]);
        }
        if (State.Any(v => !double.IsFinite(v))) throw new InvalidOperationException("Non-finite layer state.");
        return steps;
    }

    private void Stage(double[] derivative, double dt)
    {
        for (int i = 0; i < State.Length; i++) work[i] = State[i] + dt * derivative[i];
    }

    public (double[] East, double[] North) CenterVelocities()
    {
        var east = new double[n]; var north = new double[n];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int i = Cell(x, y);
            east[i] = (State[U(x, y)] + State[U(x - 1, y)]) / 2;
            north[i] = (State[V(x, y)] + State[V(x, y + 1)]) / 2;
        }
        return (east, north);
    }

    // Discrete wave energy proxy with face dual areas. Coriolis interpolation
    // on this nonuniform grid is not exactly energy-skew; drift is reported, not hidden.
    public double Energy()
    {
        double sum = 0;
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            double eta = State[Cell(x, y)], u = State[U(x, y)];
            sum += Settings.Gravity * eta * eta * Grid.CellAreaSquareMeters;
            sum += Settings.DepthMeters * u * u * meridianFace[y] * zonalDistance[y];
            if (y > 0)
            {
                double lat = Math.Asin(-1 + 2.0 * y / height);
                double area = Grid.Settings.RadiusMeters * Math.Cos(lat) * Grid.LongitudeWidth * northDistance[y];
                double v = State[V(x, y)];
                sum += Settings.DepthMeters * v * v * area;
            }
        }
        return sum / 2; // density-normalized: m^5/s², not joules without density.
    }
}
