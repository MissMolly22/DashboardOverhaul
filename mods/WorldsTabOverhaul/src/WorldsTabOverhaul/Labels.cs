namespace WorldsTabOverhaul;

// Renames the engine's own "Custom" button at the bottom of the Worlds list. Its label comes from a locale key, so
// changing what that key formats to renames it without touching the saved dash. Only the Worlds filter uses this key.
internal static class Labels
{
    private const string CustomKey = "World.Category.Custom";

    public static void AfterFormat(string key, ref string __result)
    {
        if (__result != null && key == CustomKey && ModState.SidebarActive) __result = "Custom Search";
    }
}
