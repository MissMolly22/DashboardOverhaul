using System;
using System.Collections.Generic;
using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;

namespace WorldsTabOverhaul;

// The dash's tabs are a Workspace saved to the cloud ("Private/RadiantDash/Screens"), and a game without this mod loads
// that same save. Workspace.SaveChanges captures the tabs (Slot.SaveObject) synchronously, so for the length of that
// call the search bar is put back above the list (GridLayoutTweaks), and moved down again straight after. Nothing is
// drawn in between, so you never see it; the saved dash always has the game's own layout.
internal static class SaveHook
{
    public static void Apply(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Workspace), nameof(Workspace.SaveChanges)),
            prefix: new HarmonyMethod(typeof(SaveHook), nameof(BeforeSave)),
            postfix: new HarmonyMethod(typeof(SaveHook), nameof(AfterSave)));

    private static void BeforeSave(Workspace __instance, out List<GridContainer>? __state)
    {
        __state = null;
        try
        {
            // Only a save that will happen (SaveChanges returns straight away when nothing changed), in the dash.
            if (__instance.World != Userspace.UserspaceWorld || !__instance._unsavedChanges.Value) return;
            __state = GridLayoutTweaks.PutBackForSave(__instance.Slot);
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn("Could not put the Worlds search bar back for saving the dash: " + ex.Message);
        }
    }

    private static void AfterSave(Workspace __instance, List<GridContainer>? __state)
    {
        if (__state == null || __state.Count == 0) return;
        try
        {
            GridLayoutTweaks.RestoreAfterSave(__state);
            // Moving it back down isn't a change of yours: don't let it start another save.
            __instance._unsavedChanges.Value = false;
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn("Could not move the Worlds search bar back down after saving the dash: " + ex.Message);
        }
    }
}
