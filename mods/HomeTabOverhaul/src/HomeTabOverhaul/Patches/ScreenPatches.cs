using System;
using System.Runtime.CompilerServices;
using FrooxEngine;
using HarmonyLib;

namespace HomeTabOverhaul.Patches;

// When a dash screen is shown: if it's the Home, the tab column is brought up to date (UI Edit mode may have been
// switched while the Home was hidden). The first time any screen of a dash is shown (each time the dash loads), the
// mod's own save is loaded beside the dash's (DashSave), which then puts the mod's Home and tabs on the dock.
internal static class ScreenPatches
{
    private static readonly ConditionalWeakTable<RadiantDash, object> Seen = new();

    public static void Apply(Harmony harmony)
    {
        var method = AccessTools.DeclaredMethod(typeof(RadiantDashScreen), nameof(RadiantDashScreen.Show), [])
                     ?? throw new MissingMethodException(nameof(RadiantDashScreen), nameof(RadiantDashScreen.Show));
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(ScreenPatches), nameof(AfterShow)));
    }

    private static void AfterShow(RadiantDashScreen __instance)
    {
        if (!__instance.World.IsUserspace()) return;
        var active = HomeTabOverhaul.Active;
        if (active && !Guard.Actions.Disabled)
            Guard.Actions.Run("tinting a dash screen", () => QuickSettings.OnScreenShown(__instance));
        if (Guard.Home.Disabled) return;
        var dash = __instance.Slot.GetComponentInParents<RadiantDash>();
        if (dash != null && !Seen.TryGetValue(dash, out _) && dash.Slot.GetComponentInParents<UserspaceRadiantDash>() != null)
        {
            Seen.Add(dash, new object());
            Guard.Home.Run("loading the Home layout", () => DashSave.Start(dash));
        }
        if (!active) return;
        // A folder's buttons are rebuilt each time it's opened (they must point at this session's dash).
        if (Dock.IsFolder(__instance))
            Guard.Home.Run("opening a dock folder", () => Dock.OnFolderShown(__instance));
        if (__instance is GridContainerScreen)
            Guard.Home.Run("showing the Home", () => TabsController.OnScreenShown(__instance));
    }

    // What the mod sets up once its tabs are on the dock (DashSave.SwitchOn): the mirror tab, the dock's folders, order
    // and colours, the calibrator tile's icon, and the live facets.
    public static void SetUp(RadiantDash dash)
    {
        Guard.Home.Run("updating the mirror tab", () => DashMirror.Upgrade(dash));
        Guard.Home.Run("setting up the dock folders", () => Dock.Setup(dash));
        Guard.Home.Run("updating the calibrator icon", () => Tiles.EnsureCalibratorIcon(dash.World));
        Guard.Home.Run("starting the live facets", () => LiveFacets.Start(dash));
    }
}
