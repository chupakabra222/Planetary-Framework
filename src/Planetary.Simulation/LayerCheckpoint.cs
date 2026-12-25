using Planetary.Core;

namespace Planetary.Simulation;

public sealed record LayerCheckpoint(int Version, LayerSettings Parameters, double Seconds,
    double[] State, double InitialVolume, double InitialEnergy);
