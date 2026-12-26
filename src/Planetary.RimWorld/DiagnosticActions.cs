using LudeonTK;
using Verse;

namespace Planetary.RimWorld;

public static class DiagnosticActions
{
    private static PlanetaryWorldComponent? Component => Find.World?.GetComponent<PlanetaryWorldComponent>();

    [DebugAction("Planetary", "PF: Open in-game climate lab", allowedGameStates = AllowedGameStates.Playing)]
    private static void OpenClimateLab() => Find.WindowStack.Add(new ClimateLabWindow());

    [DebugAction("Planetary", "PF: Run ALL tests and copy report", allowedGameStates = AllowedGameStates.Playing)]
    private static void RunAll()
    {
        if (Component == null) Log.Error("Planetary: no world.");
        else Component.RunAllDiagnostics();
    }

    [DebugAction("Planetary", "PF: Log simulation state", allowedGameStates = AllowedGameStates.Playing)]
    private static void LogState() => Log.Message(Component?.DiagnosticReport() ?? "Planetary: no world.");

    [DebugAction("Planetary", "PF: Toggle simulation pause", allowedGameStates = AllowedGameStates.Playing)]
    private static void TogglePause() { Component?.ToggleDiagnosticPause(); LogState(); }

    [DebugAction("Planetary", "PF: Request one physical hour", allowedGameStates = AllowedGameStates.Playing)]
    private static void RequestHour() { Component?.RequestDiagnosticHour(); Log.Message("Planetary: requested one physical hour; inspect state after processing."); }

    [DebugAction("Planetary", "PF: Validate checkpoint roundtrip", allowedGameStates = AllowedGameStates.Playing)]
    private static void ValidateSave() => Log.Message(Component?.ValidateCheckpoint() ?? "Planetary: no world.");
}
