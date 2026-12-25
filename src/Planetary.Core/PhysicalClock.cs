namespace Planetary.Core;

// RimWorld's 60000 ticks/day maps to 86400 physical seconds/day.
// The mapping is explicit; playback speed never changes physical coefficients.
public static class PhysicalClock
{
    public const double SecondsPerGameTick = 86400.0 / 60000;
    public static double FromGameTicks(long ticks)
    {
        if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks));
        return ticks * SecondsPerGameTick;
    }
}
