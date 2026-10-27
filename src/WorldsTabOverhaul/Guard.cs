using System;
using ResoniteModLoader;

namespace WorldsTabOverhaul;

// The runtime safety net. Every patch body runs through Guard.Run; the first exception switches the mod off for the
// rest of the session, removes the sidebar overlay so the normal list shows again, and the patches then do nothing.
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

    public static void Disable(string what, Exception ex)
    {
        if (Disabled) return;
        Disabled = true;
        ResoniteMod.Error($"WorldsTabOverhaul hit an error in {what} and has switched itself off until restart. " +
                          "The normal Worlds tab is back. Details: " + ex);
        try { Sidebar.RemoveAll(); } catch { /* best effort */ }
    }
}
