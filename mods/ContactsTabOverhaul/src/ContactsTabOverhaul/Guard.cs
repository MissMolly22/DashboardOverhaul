using System;
using ResoniteModLoader;

namespace ContactsTabOverhaul;

// The runtime safety net. Every patch body runs through Guard.Run; the first exception switches the mod off for the
// rest of the session, and the patches then let the original engine code run untouched (see DialogPatches).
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

    // The in-world features (personal space and nameplate choices) run inside other worlds, many times a second. An
    // error there switches only them off (everyone shows as normal again); the Contacts screen keeps working.
    public static bool SocialDisabled => _socialDisabled || Disabled;
    private static bool _socialDisabled;

    public static bool RunSocial(string what, Action action)
    {
        if (SocialDisabled) return false;
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            if (!_socialDisabled)
            {
                _socialDisabled = true;
                ResoniteMod.Error($"ContactsTabOverhaul hit an error in {what}; personal space and nameplate choices are " +
                                  "switched off until restart (the Contacts screen keeps working). Details: " + ex);
            }
            return false;
        }
    }

    public static void Disable(string what, Exception ex)
    {
        if (Disabled) return;
        Disabled = true;
        ResoniteMod.Error($"ContactsTabOverhaul hit an error in {what} and has switched itself off until restart. " +
                          "The normal Contacts screen is back. Details: " + ex);
    }
}
