using System;
using System.Collections.Generic;
using FrooxEngine;
using ResoniteModLoader;

namespace WorldsTabOverhaul;

// Whether the mod is on, and switching everything it added on or off at once: when the guard trips, and when the
// `enabled` setting (or one of the per-feature settings) changes while the game is running.
internal static class ModState
{
    public static bool Active => !Guard.Disabled && WorldsTabOverhaul.Get(WorldsTabOverhaul.Enabled);

    public static bool SidebarActive => Active && WorldsTabOverhaul.Get(WorldsTabOverhaul.ReorganizeSidebar);

    // Every Worlds tab piece the mod touches lives in the dash (userspace); this finds them wherever they are.
    public static List<T> InDash<T>() where T : Component =>
        Userspace.UserspaceWorld?.RootSlot.GetComponentsInChildren<T>() ?? [];

    // Takes out the sidebar, the Custom Search cover, thumbnail tags/hearts/icons and the world window's buttons, hands
    // the world list back its own local-worlds list, and moves the search bar back above the list. Each part is
    // undone separately, so one failing doesn't leave the others behind.
    public static void RemoveEverything()
    {
        var world = Userspace.UserspaceWorld;
        if (world == null) return;
        world.RunSynchronously(() =>
        {
            Undo("the Worlds list", Sidebar.RemoveAll);
            Undo("the thumbnails", Thumbnails.RemoveAll);
            Undo("the world window buttons", DetailButtons.RemoveAll);
            Undo("the Favorite Worlds list", FavoritesFeed.ReleaseAll);
        });
    }

    public static void ReapplyEverything()
    {
        Guard.Run("switching WorldsTabOverhaul back on", () =>
        {
            if (SidebarActive) Sidebar.ApplyAll();
            Thumbnails.RefreshAll();
            DetailButtons.RefreshAll();
        });
    }

    private static void Undo(string what, Action undo)
    {
        try { undo(); }
        catch (Exception ex) { ResoniteMod.Warn($"Could not fully remove {what}: {ex.Message}"); }
    }

    // Settings changed from the mod settings screen take effect straight away.
    public static void OnSettingChanged(ModConfigurationKey? key)
    {
        if (Guard.Disabled || key == null) return;
        Userspace.UserspaceWorld?.RunSynchronously(() =>
        {
            if (key == WorldsTabOverhaul.Enabled)
            {
                if (Active) ReapplyEverything();
                else RemoveEverything();
            }
            else if (!Active) { }
            else if (key == WorldsTabOverhaul.ReorganizeSidebar)
            {
                if (SidebarActive) Guard.Run("rebuilding the Worlds list", Sidebar.ApplyAll);
                else Undo("the Worlds list", Sidebar.RemoveAll);
            }
            else if (key == WorldsTabOverhaul.SearchBarAtBottom)
            {
                Guard.Run("moving the search bar", Sidebar.RedoLayout);
            }
            else
            {
                Guard.Run("updating the thumbnails", Thumbnails.RefreshAll);
            }
        });
    }
}
