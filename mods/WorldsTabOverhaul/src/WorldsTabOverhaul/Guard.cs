using System;
using ResoniteModLoader;

namespace WorldsTabOverhaul;

// The runtime safety net. Every patch body runs through Guard.Run; the first exception switches the mod off for the
// rest of the session and removes everything it added (ModState.RemoveEverything), so the normal Worlds tab is back.
//
// Things the user presses (hearts, the world window's buttons) and network results go through Guard.Try instead: a
// failed click, for example while offline, logs a warning and leaves the rest of the mod running.
internal static class Guard
{
    public static bool Disabled { get; private set; }

    public static bool Run(string what, Action action)
    {
        if (Disabled) return false;
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            Disable(what, ex);
            return false;
        }
    }

    public static bool Try(string what, Action action)
    {
        if (Disabled) return false;
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn($"WorldsTabOverhaul couldn't complete {what}: {ex.Message}");
            return false;
        }
    }

    public static void Disable(string what, Exception ex)
    {
        if (Disabled) return;
        Disabled = true;
        ResoniteMod.Error($"WorldsTabOverhaul hit an error in {what} and has switched itself off until restart. " +
                          "The normal Worlds tab is back. Details: " + ex);
        ModState.RemoveEverything();
    }
}
