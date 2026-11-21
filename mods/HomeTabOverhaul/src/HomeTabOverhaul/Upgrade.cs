using System.Linq;
using FrooxEngine;
using ResoniteModLoader;

namespace HomeTabOverhaul;

// Moves a dash set up by an earlier version over to the way it's kept now (DashSave). Earlier versions kept everything
// in the dash's own save: they rebuilt the game's Home into the new Home, and kept a copy of what was there before as
// a "Home (old)" tab. Here, once, when there's no saved layout of the mod's own yet:
//   - the rebuilt Home becomes the mod's Home (no longer the game's Home);
//   - "Home (old)" becomes the game's Home again: the same facets, the game's Home preset (marked as already set up and
//     customised, so the game never resets it), the game's own translated name, and the Home's place on the dock;
//   - the dock order those versions kept on the screens slot moves to the mod's own save.
// Folders, new tabs and the Dash Mirror are recognised by their tags as before; the next save takes them out of the
// dash's own save.
internal static class Upgrade
{
    private const string OldHomeName = "Home (old)";

    public static void FromSavedInDash(RadiantDash dash, Slot holder)
    {
        var container = dash.ScreensContainer;
        if (container == null) return;
        var screens = Dock.ScreensUnder(container).Concat(Dock.Foldered(dash)).ToList();
        var changed = false;

        var rebuilt = screens.OfType<GridContainerScreen>()
            .FirstOrDefault(g => g.HasPreset(typeof(HomeScreenInitializer)) && HomeBuilder.HasPanel(g));
        if (rebuilt != null)
        {
            ResoniteMod.Msg("Moving the Home built by an earlier version into the mod's own save.");
            rebuilt.Slot.Tag = DashSave.HomeTag;
            rebuilt.GetGridContainerPreset()?.Destroy();
            changed = true;
        }

        var gameHome = screens.OfType<GridContainerScreen>()
            .FirstOrDefault(g => g != rebuilt && g.HasPreset(typeof(HomeScreenInitializer)));
        var copy = screens.OfType<GridContainerScreen>()
            .FirstOrDefault(s => s != rebuilt && s.Slot.Name == OldHomeName && s.GetGridContainerPreset() == null);
        if (gameHome == null && copy?.GridContainer != null)
        {
            ResoniteMod.Msg("Making \"Home (old)\" the game's own Home again.");
            if (copy.Slot.Parent != container) copy.Slot.SetParent(container, keepGlobalTransform: false);
            var preset = copy.GridContainer.Slot.AttachComponent<GridContainerPreset>();
            preset._initializer.Value = typeof(HomeScreenInitializer);
            preset._isModified.Value = true;
            preset._initializedVersion.Value = HomeScreenInitializer.GetVersion();
            copy.Slot.Name = "Home";
            if (!copy.Label.IsDriven) copy.Label.DriveLocalized("Dash.Screens.Home");
            copy.Icon.Value = OfficialAssets.Graphics.Icons.General.Home;
            if (rebuilt != null) copy.Slot.OrderOffset = rebuilt.Slot.OrderOffset;
            changed = true;
        }

        if (!string.IsNullOrEmpty(container.Tag))
        {
            holder.Tag = container.Tag;
            container.Tag = null;
            changed = true;
        }
        if (changed) DashSave.SaveSoon(dash);
    }
}
