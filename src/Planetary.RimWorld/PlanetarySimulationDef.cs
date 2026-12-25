using Verse;

namespace Planetary.RimWorld;

// Explicit opt-in: no addon definition means no worker and no planet changes.
// Only a diagnostic wave benchmark is currently supported.
public sealed class PlanetarySimulationDef : Def
{
    public bool enableDiagnosticLayer;
    public float depthMeters = 1000;
    public float gravity = 9.81f;
    public float rotationHours = 24;
    public float perturbationMeters = 20;
    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors()) yield return error;
        bool invalid = false;
        try { Parameters().Validate(); } catch (ArgumentOutOfRangeException) { invalid = true; }
        if (invalid) yield return "Invalid diagnostic layer parameters.";
    }
    internal Planetary.Core.LayerSettings Parameters() => new(depthMeters, gravity, rotationHours, perturbationMeters);
}
