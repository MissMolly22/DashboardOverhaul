using System.Linq;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;

namespace HomeTabOverhaul;

// What the dash shows, from the mod's settings:
//   - "enabled" on: the mod's Home and dock tabs are on the dock, the game's Home set aside (DashSave.SwitchOn).
//     Off: the dash as it is without the mod; the game's Home is back (DashSave.SwitchOff).
//   - On, with tabs ("home_tabs"): the mod's Home with big facets on top and tabs below. Its divider lines follow
//     "show_dividers".
//   - On, without tabs: one full-size grid, "Flat Home", with the game's facets in their usual places and the mod's in
//     the free space. Built the first time it's needed, then kept: switching back and forth shows one and hides the
//     other, so each keeps whatever was rearranged in it.
internal static class HomeModes
{
    public const string FlatName = "Flat Home";

    private static bool Setting(ModConfigurationKey<bool> key) => HomeTabOverhaul.Config?.GetValue(key) ?? true;

    // Whether facets in the flat Home are the ones in use (for the saved Dimness and Dash Colour).
    public static bool FlatShown => !Setting(HomeTabOverhaul.ShowTabs);

    public static bool IsFlatFacet(Slot slot) => slot.FindParent(s => s.Name == HomeBuilder.FacetsPrefix + FlatName) != null;

    // ---- Applying ---------------------------------------------------------------------------------------------------

    // When the settings change: on the dash in userspace.
    public static void OnSettingsChanged()
    {
        var world = Userspace.UserspaceWorld;
        world?.RunSynchronously(() => Guard.Home.Run("applying the Home settings", () =>
        {
            var dash = world.RootSlot.GetComponentInChildren<RadiantDash>();
            if (dash == null) return;
            if (!HomeTabOverhaul.Active)
            {
                DashSave.SwitchOff(dash);
                QuickSettings.Off(dash);
                return;
            }
            if (!DashSave.Attached) DashSave.SwitchOn(dash);   // also lays the Home out (Apply)
            else Apply(dash);
            QuickSettings.Apply(dash);
        }));
    }

    // The mod's Home with or without tabs, and its divider lines.
    public static void Apply(RadiantDash dash)
    {
        var home = DashSave.ModHome(dash);
        if (home == null || !DashSave.Attached) return;
        var flat = FlatShown;
        SetLayout(home, flat);
        // Without tabs the Home's own setup may not run, so the install labels, Dimness and Dash Colour are brought up
        // to date from here too.
        if (flat) HomeBuilder.RefreshButtonsSoon(home);
    }

    // The dash opens on the Home when the game starts (otherwise the game shows whichever tab it finds first, which can
    // be a tab that puts itself first on the dock). With the mod off, that's the game's own Home.
    public static void OpenHome(RadiantDash dash)
    {
        RadiantDashScreen? target = DashSave.Attached ? DashSave.ModHome(dash) : DashSave.GameHome(dash);
        if (target != null && dash.CurrentScreen.Target != target) dash.CurrentScreen.Target = target;
    }

    // ---- Tabbed or flat --------------------------------------------------------------------------------------------

    private static void SetLayout(GridContainerScreen screen, bool flat)
    {
        var canvas = screen.ScreenCanvas?.Slot;
        var panel = canvas?.FindChild(HomeBuilder.PanelName);
        var grid = screen.GridContainer;
        if (canvas == null || panel == null || grid == null) return; // not built yet: the build applies it when done
        var active = panel.GetComponent<ValueField<int>>();
        var side = panel.FindChild("Side")?.GetComponentInChildren<GridContainer>();
        var flatGrid = canvas.FindChild(FlatName)?.GetComponent<GridContainer>();

        if (flat)
        {
            flatGrid ??= BuildFlat(screen, canvas);
            // The Home's background is drawn by its own grid, hidden now, so this grid has its own (made by
            // earlier versions without one).
            var background = flatGrid.BackgroundRoot.Slot;
            if (background.GetComponent<TiledRawImage>() == null && background.GetComponent<Image>() == null)
                HomeBuilder.AddBackground(background);
            SetShown(flatGrid, true);
            SetShown(grid, false);
            SetShown(side, false);
            // The tab drivers live on the panel: with no tab open they hide every tab's facets, and only then is
            // the panel switched off (switched off first, they'd stop and leave the open tab's facets showing).
            if (active != null) active.Value.Value = -1;
            panel.RunInUpdates(2, () =>
            {
                if (!panel.IsRemoved && active?.Value.Value == -1) panel.ActiveSelf = false;
            });
            return;
        }

        SetShown(flatGrid, false);
        SetShown(grid, true);
        SetShown(side, true);
        var wasOff = !panel.ActiveSelf;
        panel.ActiveSelf = true;
        if (active != null && active.Value.Value < 0) active.Value.Value = 0;
        var dividers = Setting(HomeTabOverhaul.ShowDividers);
        var divider = panel.FindChild("Divider");
        if (divider != null) divider.ActiveSelf = dividers;
        var sideDivider = panel.FindChild("Side")?.FindChild("Divider");
        if (sideDivider != null) sideDivider.ActiveSelf = dividers;
        if (wasOff) HomeBuilder.SetUpTabs(panel);
    }

    // A grid and the facets it holds (they live outside it, under the screen).
    private static void SetShown(GridContainer? grid, bool shown)
    {
        if (grid == null) return;
        grid.Slot.ActiveSelf = shown;
        var facets = grid.FacetsRoot.Target;
        if (facets != null && !facets.ActiveSelf_Field.IsDriven) facets.ActiveSelf = shown;
    }

    private static GridContainer BuildFlat(GridContainerScreen screen, Slot canvas)
    {
        ResoniteMod.Msg("Building the Home without tabs.");
        var grid = HomeBuilder.BuildTabGrid(screen, canvas, FlatName, Layout.TotalColumns, Layout.TotalRows);
        grid.Slot.Name = FlatName;
        grid.StartTask(async () =>
        {
            // Placed once it's laid out (only while the Home is showing).
            while (!grid.IsReady)
            {
                if (grid.IsRemoved) return;
                await default(NextUpdate);
            }
            await default(NextUpdate);
            Guard.Home.Run("placing the Home facets without tabs", () =>
            {
                foreach (var placement in Layout.FlatFacets) HomeBuilder.AddFacet(grid, placement);
                foreach (var placement in Layout.FlatLive) HomeBuilder.AddFacet(grid, placement);
                grid.NotifyModified();
            });
        });
        return grid;
    }
}
