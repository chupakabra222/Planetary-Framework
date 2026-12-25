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

var resting = new LayerExperiment(new LayerSettings(PerturbationMeters: 0));
resting.Advance(3600);
Check(resting.Snapshot().MaximumSpeed == 0 && resting.Snapshot().Maximum == 0, "Resting layer stays at rest");
var waves = new LayerExperiment(new LayerSettings(RotationHours: 0));
waves.Advance(21600);
var waveState = waves.Snapshot();
Check(Math.Abs(waveState.RelativeMassError) < 1e-12, "Layer volume conserved");
Check(waveState.MaximumSpeed > 0 && waveState.Values.All(double.IsFinite), "Layer gradient generates finite flow");
Console.WriteLine($"Nonrotating energy drift: {waveState.RelativeEnergyError:E3}");
Check(Math.Abs(waveState.RelativeEnergyError) < 0.005, "Nonrotating wave energy drift below 0.5% over six hours");
var rotating = new LayerExperiment(new LayerSettings());
rotating.Advance(21600);
var rotationState = rotating.Snapshot();
Console.WriteLine($"Rotating energy drift: {rotationState.RelativeEnergyError:E3}");
Check(Math.Abs(rotationState.RelativeMassError) < 1e-12 && rotationState.Values.All(double.IsFinite), "Rotating layer finite and volume-conservative");
Check(rotationState.East.Zip(waveState.East, (a, b) => Math.Abs(a - b)).Max() > .01, "Rotation changes calculated flow");
var refinedTime = new LayerExperiment(new LayerSettings(RotationHours: 0));
for(int i = 0; i < 2160; i++) refinedTime.Advance(10);
Check(refinedTime.Snapshot().Values.Zip(waveState.Values, (a,b) => Math.Abs(a-b)).Max() < .01,
    "Wave solution agrees with refined time step");
