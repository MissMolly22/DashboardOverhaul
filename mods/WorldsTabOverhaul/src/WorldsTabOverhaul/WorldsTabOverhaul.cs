using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;

namespace WorldsTabOverhaul;

// Reworks the dash's Worlds tab:
//  - the left-hand list is regrouped into "My Worlds" and "Topics and Tags" folders, with new Popular Worlds and
//    Favorite Worlds buttons (Sidebar, Labels);
//  - world thumbnails get a heart to favourite public worlds (Thumbnails, Favorites, FavoritesFeed);
//  - your own worlds keep the Public / Published tags from PublishedWorldMarks (Thumbnails).
// Everything the mod adds lives in the dash (userspace) and is non-persistent, so nothing is synced to other users and
// the saved dash layout is never changed: removing the mod brings the normal Worlds tab straight back.
#if DASHBOARD_OVERHAUL
// Built into DashboardOverhaul, this is one part of the combined mod rather than a mod of its own: RML loads only one
// mod per DLL. The part's settings sit in DashboardOverhaul's settings, each name starting with KeyPrefix.
public class WorldsTabOverhaul : global::DashboardOverhaul.Part
#else
public class WorldsTabOverhaul : ResoniteMod
#endif
{
#if DASHBOARD_OVERHAUL
    internal const string KeyPrefix = "worlds.";
#else
    internal const string KeyPrefix = "";
#endif

    internal const string HarmonyId = "molly.WorldsTabOverhaul";

    public override string Name => "WorldsTabOverhaul";
    public override string Author => "Miss-Molly";
    public override string Version => "1.1.0";
    public override string Link => "https://github.com/MissMolly22/WorldsTabOverhaul";

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> Enabled = new(KeyPrefix + "enabled",
        "Turn the whole mod on or off. Off puts the normal Worlds tab back straight away.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ShowTags = new(KeyPrefix + "show_tags",
        "Show the Public and Published tags on your worlds' thumbnails.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> OnlyMyWorlds = new(KeyPrefix + "only_my_worlds",
        "Only tag your worlds in the My Created Worlds list. Turn off to also tag them in every other world list.",
        () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ShowHearts = new(KeyPrefix + "show_hearts",
        "Show the favourite heart on public world thumbnails.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ReorganizeSidebar = new(KeyPrefix + "reorganize_sidebar",
        "Regroup the Worlds tab's left-hand list into folders, with Popular Worlds, Favorite Worlds and Custom Search.",
        () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SearchBarAtBottom = new(KeyPrefix + "search_bar_at_bottom",
        "Put the search bar and page buttons below the world list (needs reorganize_sidebar). Off moves them back above.",
        () => true);

    internal static ModConfiguration? Config;

    internal static bool Get(ModConfigurationKey<bool> key) => Config?.GetValue(key) ?? true;

    public override void OnEngineInit()
    {
        Config = GetConfiguration();

        var missing = EngineCheck.FindMissingMembers();
        if (missing.Count > 0)
        {
            Warn("The engine's Worlds tab has changed, so WorldsTabOverhaul is staying off. Missing: " + string.Join(", ", missing));
            return;
        }

        var harmony = new Harmony(HarmonyId);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(LegacyWorldThumbnailItem), "UpdateInfo"),
            postfix: new HarmonyMethod(typeof(Thumbnails), nameof(Thumbnails.AfterUpdateInfo)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(LegacyWorldListManager), "OnChanges"),
            prefix: new HarmonyMethod(typeof(FavoritesFeed), nameof(FavoritesFeed.BeforeOnChanges)));
        // Always patched; each patch checks the settings when it runs, so they can be changed while the game is open.
        harmony.Patch(AccessTools.DeclaredMethod(typeof(WorldFilterFacetPreset), "Build"),
            postfix: new HarmonyMethod(typeof(Sidebar), nameof(Sidebar.AfterBuild)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(FacetPreset), "OnLoading"),
            postfix: new HarmonyMethod(typeof(Sidebar), nameof(Sidebar.AfterLoading)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(LocaleResource), "Format"),
            postfix: new HarmonyMethod(typeof(Labels), nameof(Labels.AfterFormat)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(LegacyWorldDetail), "UpdateSelected"),
            postfix: new HarmonyMethod(typeof(DetailButtons), nameof(DetailButtons.AfterUpdateSelected)));
        // Keeps the moved search bar out of the dash's cloud save, so removing the mod leaves the game's own layout.
        SaveHook.Apply(harmony);
        FavoritesFeed.Init();
        if (Config != null) Config.OnThisConfigurationChanged += change => ModState.OnSettingChanged(change.Key);
        Msg("Patched the Worlds tab.");
    }
}
