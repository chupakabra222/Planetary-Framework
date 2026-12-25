using HarmonyLib;
using Verse;
using Verse.Profile;

namespace Planetary.RimWorld;

[StaticConstructorOnStartup]
public static class DiagnosticLifecycle
{
    static DiagnosticLifecycle() => new Harmony("chupakabra222.planetaryframework.diagnostic").PatchAll(typeof(DiagnosticLifecycle).Assembly);
}

[HarmonyPatch(typeof(MemoryUtility), nameof(MemoryUtility.ClearAllMapsAndWorld))]
public static class DiagnosticWorldCleanup
{
    private static void Prefix()
    {
        var component = Find.World?.GetComponent<PlanetaryWorldComponent>();
        if (component != null) _ = Observe(component.StopAsync().AsTask());
    }
    private static async Task Observe(Task completion)
    {
        // No game API on a continuation thread. The worker retains pure data only.
        try { await completion.ConfigureAwait(false); } catch { /* worker failure is already diagnostic state */ }
    }
}
