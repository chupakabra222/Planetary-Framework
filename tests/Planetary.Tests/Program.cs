using Planetary.Core;
using Planetary.Numerics;
using Planetary.Simulation;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}");
}
var grid = new SphericalGrid(new SimulationSettings());
Check(Math.Abs(grid.CellAreaSquareMeters * grid.Count /
    (4 * Math.PI * Math.Pow(grid.Settings.RadiusMeters, 2)) - 1) < 1e-14, "Sphere area");
var transport = new ZonalTransport(grid);
var uniform = Enumerable.Repeat(0.75, grid.Count).ToArray();
transport.Advance(uniform, 86400, 2 * Math.PI / 86400);
Check(uniform.All(v => v == 0.75), "Uniform field remains uniform");
var experiment = new TransportExperiment(new SimulationSettings());
for (int i = 0; i < 96; i++) experiment.Advance(900);
var snapshot = experiment.Snapshot();
Check(Math.Abs(snapshot.RelativeMassError) < 1e-12, "Mass conserved over one revolution");
Check(snapshot.Minimum >= 0 && snapshot.Maximum <= 1, "Positivity and maximum principle");
var copy = snapshot.Values;
copy[0] = -99;
Check(experiment.Snapshot().Values[0] >= 0, "Snapshot does not expose internal field");
var invalidRejected = false;
try { experiment.Advance(double.NaN); } catch (ArgumentOutOfRangeException) { invalidRejected = true; }
Check(invalidRejected, "Invalid time rejected");

// Smooth periodic benchmark: numerical error must decrease with refinement.
static double Error(int width)
{
    var g = new SphericalGrid(new SimulationSettings(width, 8));
    var values = Enumerable.Range(0, g.Count).Select(i => 1 + .5 * Math.Cos(g.Center(i).Longitude)).ToArray();
    new ZonalTransport(g).Advance(values, 21600, 2 * Math.PI / 86400);
    return Math.Sqrt(values.Select((v, i) => Math.Pow(v - (1 + .5 * Math.Cos(g.Center(i).Longitude - Math.PI / 2)), 2)).Average());
}
Check(Error(128) < Error(64) && Error(64) < Error(32), "Smooth solution converges with grid refinement");
