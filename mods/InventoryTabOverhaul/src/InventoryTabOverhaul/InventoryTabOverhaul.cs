using System;
using HarmonyLib;
using ResoniteModLoader;

namespace InventoryTabOverhaul;

// Reworks the dash's Inventory screen along the lines of a desktop file explorer: a fixed toolbar in sections (buttons
// grey out instead of disappearing), a breadcrumb path bar, and a sidebar of pinned and recently visited folders.
// Every patch is small and guarded: if the engine has changed shape (EngineCheck) or anything throws at runtime
// (Guard), the mod steps aside and the normal Inventory screen runs.
#if DASHBOARD_OVERHAUL
// Built into DashboardOverhaul, this is one part of the combined mod rather than a mod of its own: RML loads only one
// mod per DLL. The part's settings sit in DashboardOverhaul's settings, each name starting with KeyPrefix.
public class InventoryTabOverhaul : global::DashboardOverhaul.Part
#else
public class InventoryTabOverhaul : ResoniteMod
#endif
{
#if DASHBOARD_OVERHAUL
    internal const string KeyPrefix = "inventory.";
#else
    internal const string KeyPrefix = "";
#endif

    internal const string HarmonyId = "molly.InventoryTabOverhaul";

    public override string Name => "InventoryTabOverhaul";
    public override string Author => "Miss-Molly";
    public override string Version => "1.1.0";
    public override string Link => "https://github.com/MissMolly22/InventoryTabOverhaul";

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ShowSidebar = new(KeyPrefix + "show_sidebar",
        "Show the sidebar of pinned and recent folders on the left of the Inventory.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ShowRecent = new(KeyPrefix + "show_recent",
        "Show the Recent folders section in the sidebar.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> RecentCount = new(KeyPrefix + "recent_count",
        "How many recently visited folders to remember.", () => 8);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> SidebarWidth = new(KeyPrefix + "sidebar_width",
        "Width of the sidebar.", () => 230f);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ShowDetails = new(KeyPrefix + "show_details_panel",
        "Show the panel on the right of the Inventory (sorting, details of the selected item, folder colours).", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> DetailsWidth = new(KeyPrefix + "details_panel_width",
        "Width of the panel on the right.", () => 280f);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SimulateFailure = new(KeyPrefix + "simulate_failure",
        "Debug: throw inside the Inventory rework to test the fallback to the normal screen. Turns itself off at every start.",
        () => false);

    internal static ModConfiguration? Config;

    public override void OnEngineInit()
    {
        Config = GetConfiguration();
        // RML saves every setting, so a fallback test left on would carry into the next session. It only ever lasts
        // for the session it was turned on in.
        if (Config?.GetValue(SimulateFailure) == true)
        {
            Config.Set(SimulateFailure, false);
            Config.Save();
            Msg("Turned the simulate_failure test setting back off for this session.");
        }

        var missing = EngineCheck.FindMissingMembers();
        if (missing.Count > 0)
        {
            Warn("The engine's Inventory screen has changed, so InventoryTabOverhaul is staying off. Missing: " + string.Join(", ", missing));
            return;
        }

        var harmony = new Harmony(HarmonyId);
        try
        {
            BrowserPatches.Apply(harmony);
            Msg("Patched the Inventory screen.");
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(HarmonyId);
            Error("Failed to patch the Inventory screen; all InventoryTabOverhaul patches were removed: " + ex);
        }
    }

    internal static void ThrowIfSimulatingFailure()
    {
        if (Config?.GetValue(SimulateFailure) == true)
            throw new InvalidOperationException("simulate_failure is on (test of the fallback).");
    }
}
