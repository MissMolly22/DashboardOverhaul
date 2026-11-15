using System;
using SettingsTabOverhaul.Patches;
using HarmonyLib;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// Reorganizes the dash's Settings screen: a Basic Settings page with the everyday settings, and every original category
// folded into a collapsible Advanced Settings folder. Every patch is small and guarded: if the engine has changed shape
// (EngineCheck) or anything throws at runtime (Guard), the mod steps aside and the normal Settings screen runs.
#if DASHBOARD_OVERHAUL
// Built into DashboardOverhaul, this is one part of the combined mod rather than a mod of its own: RML loads only one
// mod per DLL. The part's settings sit in DashboardOverhaul's settings, each name starting with KeyPrefix.
public class SettingsTabOverhaul : global::DashboardOverhaul.Part
#else
public class SettingsTabOverhaul : ResoniteMod
#endif
{
#if DASHBOARD_OVERHAUL
    internal const string KeyPrefix = "settings.";
#else
    internal const string KeyPrefix = "";
#endif

    internal const string HarmonyId = "molly.SettingsTabOverhaul";

    public override string Name => "SettingsTabOverhaul";
    public override string Author => "Miss-Molly";
    public override string Version => "1.1.0";
    public override string Link => "https://github.com/MissMolly22/SettingsTabOverhaul";

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> CategoryRowHeight = new(KeyPrefix + "category_row_height",
        "Height of the category buttons on the left (the game uses 64). Lower it if the last categories are hidden under the dash's bottom bar; 0 leaves them alone. Applies the next time the Settings screen rebuilds.",
        () => CategoryRows.DefaultHeight);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> LogBasicItems = new(KeyPrefix + "log_basic_items",
        "Debug: log every item the Basic Settings page is built from (keys, paths and groups).", () => false);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> LogLayout = new(KeyPrefix + "log_layout",
        "Debug: log the Settings screen's slots and components once, shortly after it first opens.", () => false);

    internal static ModConfiguration? Config;

    public override void OnEngineInit()
    {
        Config = GetConfiguration();

        var missing = EngineCheck.FindMissingMembers();
        if (missing.Count > 0)
        {
            Warn("The engine's Settings screen has changed, so SettingsTabOverhaul is staying off. Missing: " + string.Join(", ", missing));
            return;
        }

        var harmony = new Harmony(HarmonyId);
        try
        {
            FeedPatches.Apply(harmony);
            Msg("Patched the Settings screen.");
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(HarmonyId);
            Error("Failed to patch the Settings screen; all SettingsTabOverhaul patches were removed: " + ex);
        }
    }
}
