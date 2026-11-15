using System;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// The runtime safety net. Every patch body runs through Guard.Run; the first exception switches the mod off for the
// rest of the session, and the patches then let the original engine code run untouched (see FeedPatches).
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
        ResoniteMod.Error($"SettingsTabOverhaul hit an error in {what} and has switched itself off until restart. " +
                          "The normal Settings screen comes back the next time it reloads. Details: " + ex);
        // Categories folded into a collapsed Advanced folder would otherwise stay hidden until the screen is rebuilt.
        AdvancedFolder.ShowEverything();
        SearchBox.RemoveAll();
        PinButtons.RemoveAll();
    }
}
