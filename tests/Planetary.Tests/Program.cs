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

Check(PhysicalClock.FromGameTicks(60000) == 86400, "Explicit game-day physical-time mapping");
var precisionCheckpoint = new LayerExperiment(new LayerSettings()).Checkpoint();
foreach (double time in new[] { 361.43999999999954, 1441.4400000000344, 3961.4399999999996, 5041.440000000034 })
{
    var regression = precisionCheckpoint with { Seconds = time };
    var decoded = CheckpointCodec.Deserialize(CheckpointCodec.Serialize(regression));
    Check(BitConverter.DoubleToInt64Bits(decoded.Seconds) == BitConverter.DoubleToInt64Bits(time),
        "Exact codec preserves reported fractional time " + time.ToString("R"));
}
var exactField = precisionCheckpoint with { Seconds = 361.43999999999954 };
exactField.State[0] = Math.BitIncrement(exactField.State[0]);
exactField.State[1] = double.Epsilon; exactField.State[2] = -double.Epsilon;
exactField.State[3] = -0.0;
var decodedField = CheckpointCodec.Deserialize(CheckpointCodec.Serialize(exactField));
Check(exactField.State.Select(BitConverter.DoubleToInt64Bits).SequenceEqual(decodedField.State.Select(BitConverter.DoubleToInt64Bits)) &&
    exactField.Parameters == decodedField.Parameters && exactField.InitialEnergy == decodedField.InitialEnergy &&
    exactField.InitialVolume == decodedField.InitialVolume, "Exact codec preserves fields including subnormals and negative zero");
Check(CheckpointCodec.Deserialize(System.Text.Json.JsonSerializer.Serialize(precisionCheckpoint)).State.SequenceEqual(precisionCheckpoint.State),
    "Exact codec accepts legacy numeric checkpoint JSON");
Check(BitConverter.DoubleToInt64Bits(CheckpointCodec.DecodeDouble(CheckpointCodec.EncodeDouble(361.43999999999954))) ==
    BitConverter.DoubleToInt64Bits(361.43999999999954), "Exact saved target time roundtrip");
bool invalidBits = false;
try { CheckpointCodec.DecodeDouble("f64:7FF0000000000000"); } catch (FormatException) { invalidBits = true; }
Check(invalidBits, "Exact codec rejects encoded infinity");
Check((await DiagnosticSuite.RunAsync(exactField)).Contains("RESULT: PASS; failures=0"), "One-command suite on reported fractional checkpoint");
var diagnostic = new LayerExperiment(new LayerSettings());
Check((await DiagnosticSuite.RunAsync(diagnostic.Checkpoint())).Contains("RESULT: PASS; failures=0"), "One-command suite on fresh checkpoint");
Check(CheckpointDiagnostics.ValidateRoundtrip(diagnostic.Checkpoint()).StartsWith("PASS"), "Fresh diagnostic checkpoint roundtrip");
diagnostic.Advance(3600);
Check((await DiagnosticSuite.RunAsync(diagnostic.Checkpoint())).Contains("RESULT: PASS; failures=0"), "One-command suite on advanced checkpoint");
Check(CheckpointDiagnostics.ValidateRoundtrip(diagnostic.Checkpoint()).StartsWith("PASS"), "Diagnostic hour checkpoint roundtrip");
var diagnosticReload = new LayerExperiment(System.Text.Json.JsonSerializer.Deserialize<LayerCheckpoint>(
    System.Text.Json.JsonSerializer.Serialize(diagnostic.Checkpoint()))!);
Check(CheckpointDiagnostics.ValidateRoundtrip(diagnosticReload.Checkpoint()).StartsWith("PASS"), "Reloaded diagnostic checkpoint roundtrip");
var invalidDiagnostic = diagnostic.Checkpoint(); invalidDiagnostic.State[0] = double.NaN;
Check(CheckpointDiagnostics.ValidateRoundtrip(invalidDiagnostic).StartsWith("FAIL with exception"), "Diagnostic reports invalid checkpoint instead of PASS");
var saved = rotating.Checkpoint();
string checkpointJson = CheckpointCodec.Serialize(saved);
var loaded = new LayerExperiment(CheckpointCodec.Deserialize(checkpointJson));
rotating.Advance(900); loaded.Advance(900);
Check(rotating.Snapshot().Values.SequenceEqual(loaded.Snapshot().Values), "Checkpoint resumes identical numerical trajectory");
saved.State[0] = double.NaN;
bool badCheckpoint = false;
try { _ = new LayerExperiment(saved); } catch (ArgumentException) { badCheckpoint = true; }
Check(badCheckpoint, "Non-finite checkpoint rejected");

var process = Planetary.Simulation.Processes.MaterialProcess.Parse(
    "<MaterialProcess id=\"release\" input=\"stored\" output=\"air\" inputKgPerSecond=\"0.1\" outputKgPerSecond=\"0.1\" />");
var reservoirs = new Dictionary<string, double> { ["stored"] = 2, ["air"] = 3 };
Check(process.Execute(reservoirs, 100) == 2 && reservoirs["stored"] == 0 && reservoirs["air"] == 5,
    "XML transfer conserves mass and stops at exhausted input");
bool invalidProcess = false;
try { Planetary.Simulation.Processes.MaterialProcess.Parse(
    "<MaterialProcess id=\"bad\" input=\"stored\" output=\"air\" inputKgPerSecond=\"1\" outputKgPerSecond=\"2\" />"); }
catch (FormatException) { invalidProcess = true; }
Check(invalidProcess, "XML executor rejects mass creation");

await using (var worker = new SimulationWorker(new LayerExperiment(new LayerSettings()), 1))
{
    Check(worker.TryAdvance(900, out var completion), "Worker accepts bounded command");
    var result = await completion!;
    Check(result.Seconds == 900 && worker.Failure == null, "Worker publishes calculated state");
    result.Values[0] = -999;
    Check(worker.Snapshot().Values[0] != -999, "Worker snapshot isolated from caller");
    var reference = new LayerExperiment(new LayerSettings()); reference.Advance(900);
    Check(worker.Snapshot().Values.SequenceEqual(reference.Snapshot().Values), "Worker matches synchronous solver");
    Check(CheckpointDiagnostics.ValidateRoundtrip(worker.Checkpoint()).StartsWith("PASS"), "Worker checkpoint roundtrip");
}

var waterColumn = new Planetary.Atmosphere.SurfaceWaterColumn(288, 100, 2, 4e6);
double waterBefore = waterColumn.TotalWater, energyBefore = waterColumn.TotalEnergy;
waterColumn.ExchangeWater(3, 1);
Check(waterColumn.TotalWater == waterBefore && Math.Abs(waterColumn.TotalEnergy - energyBefore) < 1e-6,
    "Water exchange conserves mass and latent plus sensible energy");
waterColumn.Radiate(3600, 340, 1, .3);
Check(Math.Abs(waterColumn.TotalEnergy - energyBefore - waterColumn.NetExternalEnergy) < 1e-5,
    "Radiation energy ledger matches external flux");
double equilibrium = Math.Pow(238 / Planetary.Atmosphere.SurfaceWaterColumn.StefanBoltzmann, .25);
var equilibriumColumn = new Planetary.Atmosphere.SurfaceWaterColumn(equilibrium, 1, 0, 4e6);
equilibriumColumn.Radiate(86400, 340, 1, .3);
Check(Math.Abs(equilibriumColumn.TemperatureKelvin - equilibrium) < 1e-10, "Radiative equilibrium remains stationary");

var coupled = new ClimateExperiment(new ClimateSettings(LongitudeCells: 24, LatitudeCells: 12));
coupled.Advance(86400);
var coupledState = coupled.Snapshot();
Console.WriteLine($"Coupled energy residual {coupledState.RelativeEnergyResidual:E6}; water {coupledState.RelativeWaterError:E6}");
Check(Math.Abs(coupledState.RelativeWaterError) < 1e-12 && Math.Abs(coupledState.RelativeEnergyResidual) < 1e-10,
    "Coupled radiation and phase exchange conserve water and account for external energy");
Check(coupledState.SurfaceKelvin.Max() - coupledState.SurfaceKelvin.Min() > .1 && coupledState.Vapour.Max() > 0,
    "Solar geometry produces temperature gradients and evaporation");
var coldClimate = new ClimateExperiment(new ClimateSettings(LongitudeCells: 24, LatitudeCells: 12, InitialTemperature: 265));
var initialIce = coldClimate.Snapshot().Ice.Sum();
for (int day = 0; day < 5; day++) coldClimate.Advance(86400);
Check(coldClimate.Snapshot().Ice.Sum() <= initialIce && Math.Abs(coldClimate.Snapshot().RelativeWaterError) < 1e-12,
    "Cold climate preserves water through ice and liquid phases");
var darkClimate = new ClimateExperiment(new ClimateSettings(LongitudeCells: 24, LatitudeCells: 12, SolarFlux: 0));
darkClimate.Advance(86400);
Check(darkClimate.Snapshot().SurfaceKelvin.Average() < coupledState.SurfaceKelvin.Average(),
    "Removing solar flux causes physical cooling");
var climateSave = coupled.Checkpoint();
var climateRestored = new ClimateExperiment(CheckpointCodec.DeserializeClimate(CheckpointCodec.SerializeClimate(climateSave)));
coupled.Advance(21600); climateRestored.Advance(21600);
Check(coupled.Checkpoint().SurfaceEnergy.SequenceEqual(climateRestored.Checkpoint().SurfaceEnergy) &&
    coupled.Checkpoint().AirEnergy.SequenceEqual(climateRestored.Checkpoint().AirEnergy) &&
    coupled.Checkpoint().Vapour.SequenceEqual(climateRestored.Checkpoint().Vapour) &&
    coupled.Checkpoint().SurfaceWater.SequenceEqual(climateRestored.Checkpoint().SurfaceWater) &&
    coupled.Checkpoint().Seconds == climateRestored.Checkpoint().Seconds,
    "Coupled climate exact checkpoint resumes identical trajectory");
Check(Planetary.Simulation.Processes.ClimateDefinition.Parse("<Climate solarFlux=\"0\" />").SolarFlux == 0,
    "Climate XML controls typed physical parameter");
bool badClimateXml = false;
try { Planetary.Simulation.Processes.ClimateDefinition.Parse("<Climate cycloneProbability=\"1\" />"); }
catch (FormatException) { badClimateXml = true; }
Check(badClimateXml, "Climate XML rejects unknown fictitious event controls");
var frozen = new Planetary.Atmosphere.CoupledClimate(new ClimateSettings(LongitudeCells:24,LatitudeCells:12,InitialTemperature:265));
double iceBefore = frozen.Ice(0), waterTotal = frozen.TotalWater;
frozen.SurfaceEnergy[0] += 3e8; // First warm the frozen surface to 273.15 K, then supply fusion heat.
Check(frozen.Ice(0) < iceBefore && frozen.TotalWater == waterTotal,
    "Added energy melts ice without creating or deleting water");
var rainModel = new Planetary.Atmosphere.CoupledClimate(new ClimateSettings(LongitudeCells:24,LatitudeCells:12));
rainModel.Vapour[0] = 50;
rainModel.AirEnergy[0] += 50 * Planetary.Atmosphere.CoupledClimate.VaporizationHeat;
double rainWater = rainModel.TotalWater, rainEnergy = rainModel.TotalEnergy;
rainModel.Advance(60);
Check(rainModel.Precipitation[0] > 0 && Math.Abs((rainModel.TotalWater-rainWater)/rainWater) < 1e-12 &&
    Math.Abs((rainModel.TotalEnergy-rainEnergy-rainModel.ExternalEnergy)/rainEnergy) < 1e-10,
    "Supersaturation causes precipitation with conserved water and latent energy");
var coarseClimate = new Planetary.Atmosphere.CoupledClimate(new ClimateSettings(LongitudeCells:24,LatitudeCells:12));
var fineClimate = new Planetary.Atmosphere.CoupledClimate(new ClimateSettings(LongitudeCells:24,LatitudeCells:12));
var referenceClimate = new Planetary.Atmosphere.CoupledClimate(new ClimateSettings(LongitudeCells:24,LatitudeCells:12));
coarseClimate.Advance(21600,60); fineClimate.Advance(21600,30); referenceClimate.Advance(21600,15);
double TimeError(Planetary.Atmosphere.CoupledClimate m) => Enumerable.Range(0,m.Grid.Count)
    .Select(i=> Math.Abs(m.SurfaceTemperature(i)-referenceClimate.SurfaceTemperature(i))).Average();
Check(TimeError(fineClimate) < TimeError(coarseClimate), "Coupled temperature converges with time refinement");
var climateWorkerTest = new ClimateWorker(new ClimateSettings(LongitudeCells:24,LatitudeCells:12));
Check(climateWorkerTest.TryAdvance(3600), "Climate worker accepts physical time");
await climateWorkerTest.DisposeAsync();
var climateReference = new ClimateExperiment(new ClimateSettings(LongitudeCells:24,LatitudeCells:12)); climateReference.Advance(3600);
Check(climateWorkerTest.Failure == null && climateWorkerTest.Snapshot().SurfaceKelvin.SequenceEqual(climateReference.Snapshot().SurfaceKelvin),
    "Climate worker drains queue and matches synchronous model");
Check(!climateWorkerTest.TryAdvance(1), "Stopped climate worker rejects time");
double SphereDiffusionError(int width)
{
    var m = new Planetary.Atmosphere.CoupledClimate(new ClimateSettings(LongitudeCells:width,LatitudeCells:width/2,
        SolarFlux:0, AtmosphericEmissivity:0,InitialTemperature:273.15,WaterKgPerSquareMeter:0,
        BulkExchangeMetersPerSecond:0,SensibleExchangeWattsPerSquareMeterKelvin:0));
    for (int i=0;i<m.Grid.Count;i++) m.AirEnergy[i] = m.Settings.AtmosphericHeatCapacity * 10 * Math.Sin(m.Grid.Center(i).Latitude);
    m.Advance(86400);
    double factor = Math.Exp(-2 * m.Settings.HorizontalDiffusivity * 86400 / Math.Pow(m.Grid.Settings.RadiusMeters,2));
    return Enumerable.Range(0,m.Grid.Count).Select(i=>Math.Abs(m.AirTemperature(i)-273.15-10*factor*Math.Sin(m.Grid.Center(i).Latitude))).Average();
}
Check(SphereDiffusionError(48) < SphereDiffusionError(24), "Spherical diffusion converges on analytic latitude eigenmode");

var uniformGas=CompressibleGas.FromPrimitive(1.2,20,-5,100000);
Check(CompressibleGas.Rusanov(uniformGas,uniformGas,1,0)==CompressibleGas.Flux(uniformGas,1,0),
    "Nonlinear Euler numerical flux is consistent");
var gasLeft=CompressibleGas.FromPrimitive(1,0,0,1);
var gasRight=CompressibleGas.FromPrimitive(.125,0,0,.1);
var forwardFlux=CompressibleGas.Rusanov(gasLeft,gasRight,1,0);
var reverseFlux=CompressibleGas.Rusanov(gasRight,gasLeft,-1,0);
Check((forwardFlux+reverseFlux)==default(GasState),"Euler face flux reverses exactly with orientation");
var uniformEuler=new CartesianGasBenchmark(16,8,1000,1000,(_,_)=>uniformGas);
uniformEuler.Advance(100);
Check(uniformEuler.State.All(s=>Math.Abs(s.Density/uniformGas.Density-1)<1e-13 &&
    Math.Abs(s.MomentumX/uniformGas.MomentumX-1)<1e-13 && Math.Abs(s.MomentumY/uniformGas.MomentumY-1)<1e-13 &&
    Math.Abs(s.Energy/uniformGas.Energy-1)<1e-13),"Nonlinear Euler preserves uniform moving gas within roundoff");
var shock=new CartesianGasBenchmark(128,4,1.0/128,1,(x,_)=>x<64?gasLeft:gasRight);
var gasIntegral=shock.Integral();shock.Advance(.08);var afterGas=shock.Integral();
Check(Math.Abs(afterGas.Density-gasIntegral.Density)<1e-12 && Math.Abs(afterGas.MomentumX-gasIntegral.MomentumX)<1e-12 &&
    Math.Abs(afterGas.MomentumY-gasIntegral.MomentumY)<1e-12 && Math.Abs(afterGas.Energy-gasIntegral.Energy)<1e-12,
    "Nonlinear shock evolution conserves mass momentum and total energy");
Check(shock.State.All(s=>s.Density>0 && CompressibleGas.Pressure(s)>0) && shock.State.Any(s=>Math.Abs(s.MomentumX)>.01),
    "Pressure discontinuity generates flow without event spawning or negative gas states");
double ContactError(int width)
{
    var m=new CartesianGasBenchmark(width,4,1.0/width,1,(x,_)=>CompressibleGas.FromPrimitive(1+.2*Math.Sin(2*Math.PI*(x+.5)/width),.5,0,1));
    m.Advance(.2);
    return m.State.Select((s,i)=>Math.Abs(s.Density-(1+.2*Math.Sin(2*Math.PI*((i%width+.5)/width-.1))))).Average();
}
Check(ContactError(128)<ContactError(64) && ContactError(64)<ContactError(32),"Euler advected contact converges with grid refinement");
var sodContact=ExactShockTube.Sample(0);
Check(Math.Abs(sodContact.Pressure-.303130178)<1e-8 && Math.Abs(sodContact.Velocity-.92745262)<1e-8,
    "Exact Sod reference reproduces published star pressure and velocity");
double ShockError(int width)
{
    var m=new CartesianGasBenchmark(width,4,1.0/width,1,(x,_)=>x<width/2?gasLeft:gasRight);m.Advance(.08);
    // Central discontinuity only: periodic image waves cannot reach this sampling interval.
    return Enumerable.Range(width/4,width/2).Select(x=>Math.Abs(m.State[x].Density-
        ExactShockTube.Sample(((x+.5)/width-.5)/.08).Density)).Average();
}
Check(ShockError(256)<ShockError(128) && ShockError(128)<ShockError(64),
    "Nonlinear gas converges to exact Sod shock rarefaction and contact solution");
