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
public class WorldsTabOverhaul : ResoniteMod
{
    internal const string HarmonyId = "molly.WorldsTabOverhaul";

    public override string Name => "WorldsTabOverhaul";
    public override string Author => "Miss-Molly";
    public override string Version => "1.0.0";
    public override string Link => "https://github.com/MissMolly22/WorldsTabOverhaul";

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> Enabled = new("enabled",
        "Show the Public and Published tags on your worlds' thumbnails.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> OnlyMyWorlds = new("only_my_worlds",
        "Only tag worlds in the My Created Worlds list. Turn off to also tag your own worlds in every other world list.",
        () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ShowHearts = new("show_hearts",
        "Show the favourite heart on public world thumbnails.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ReorganizeSidebar = new("reorganize_sidebar",
        "Regroup the Worlds tab's left-hand list into folders (applies the next time Resonite starts).", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SearchBarAtBottom = new("search_bar_at_bottom",
        "Put the search bar and page buttons below the world list. Turning it off moves them back above it.", () => true);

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
        if (Get(ReorganizeSidebar))
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(WorldFilterFacetPreset), "Build"),
                postfix: new HarmonyMethod(typeof(Sidebar), nameof(Sidebar.AfterBuild)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FacetPreset), "OnLoading"),
                postfix: new HarmonyMethod(typeof(Sidebar), nameof(Sidebar.AfterLoading)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(LocaleResource), "Format"),
                postfix: new HarmonyMethod(typeof(Labels), nameof(Labels.AfterFormat)));
        }
        harmony.Patch(AccessTools.DeclaredMethod(typeof(LegacyWorldDetail), "UpdateSelected"),
            postfix: new HarmonyMethod(typeof(DetailButtons), nameof(DetailButtons.AfterUpdateSelected)));
        FavoritesFeed.Init();
        Msg("Patched the Worlds tab.");
    }
}
