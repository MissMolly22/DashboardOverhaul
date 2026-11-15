using System.Collections.Generic;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using HarmonyLib;

namespace SettingsTabOverhaul.Patches;

// The Harmony hooks. Each one is a thin wrapper: the real work lives in SettingsFeed and AdvancedFolder, and every call
// goes through Guard so an exception switches the mod off instead of breaking the screen. Prefixes that skip the
// original only do so after their own work succeeded.
internal static class FeedPatches
{
    public static void Apply(Harmony harmony)
    {
        // Patched one at a time, so a missing method fails here (and SettingsTabOverhaul.OnEngineInit unpatches
        // everything) rather than leaving half the hooks in place.
        Patch(harmony, typeof(SettingsDataFeed), "Enumerate", EngineCheck.EnumerateParameters, postfix: nameof(AfterEnumerate));
        Patch(harmony, typeof(SettingsDataFeed), "PathSegmentName", [typeof(string), typeof(int)], prefix: nameof(BeforePathSegmentName));
        Patch(harmony, typeof(SettingsDataFeed), "ListenToUpdates", EngineCheck.ListenParameters, prefix: nameof(BeforeListen));
        Patch(harmony, typeof(SettingsDataFeed), "UnregisterListener", EngineCheck.UnregisterParameters, prefix: nameof(BeforeUnregister));
        Patch(harmony, typeof(DataFeedViewBase), "SetCategoryPath", [typeof(IEnumerable<string>)], prefix: nameof(BeforeSetCategoryPath));
        Patch(harmony, typeof(DataFeedViewBase), "OpenSubCategory", [typeof(IEnumerable<string>)], prefix: nameof(BeforeOpenSubCategory));
        Patch(harmony, typeof(SetDataFeedCategory), "Pressed", [typeof(IButton), typeof(ButtonEventData)],
            prefix: nameof(BeforeCategoryPressed));
        Patch(harmony, typeof(RootCategoryView), "FeedItemAdded", [typeof(DataFeedItem)], postfix: nameof(AfterItemChanged));
        Patch(harmony, typeof(RootCategoryView), "FeedItemUpdated", [typeof(DataFeedItem)], postfix: nameof(AfterItemChanged));
    }

    private static void Patch(Harmony harmony, System.Type type, string method, System.Type[] parameters, string? prefix = null, string? postfix = null) =>
        harmony.Patch(AccessTools.DeclaredMethod(type, method, parameters) ?? throw new MissingMethodException(type.Name, method),
            prefix: prefix == null ? null : new HarmonyMethod(typeof(FeedPatches), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(FeedPatches), postfix));

    // Every read of the Settings feed: the button list, and each page. Positional arguments because the parameter
    // names have changed between game versions (groupKeys / groupingKeys).
    private static void AfterEnumerate(SettingsDataFeed __instance, ref IAsyncEnumerable<DataFeedItem> __result,
        IReadOnlyList<string> __0, IReadOnlyList<string> __1, string __2, object __3)
    {
        if (Guard.Disabled) return;
        var original = __result;
        IAsyncEnumerable<DataFeedItem>? replaced = null;
        Guard.Run("reading the Settings screen", () => replaced = SettingsFeed.Enumerate(__instance, original, __0, __1, __2, __3));
        if (replaced != null) __result = replaced;
    }

    // Breadcrumb names ("Basic Settings" rather than the raw key).
    private static bool BeforePathSegmentName(string pathSegment, ref LocaleString __result)
    {
        if (Guard.Disabled) return true;
        var name = SettingsFeed.SegmentName(pathSegment);
        if (name == null) return true;
        __result = name;
        return false;
    }

    // The screen subscribes to changes on the page it shows. Our own pages have nothing to subscribe to (the settings
    // on them keep themselves up to date); a sub-page subscribes under its real path, and unsubscribes the same way.
    private static bool BeforeListen(ref IReadOnlyList<string> __0) => RewriteListenerPath(ref __0);

    private static bool BeforeUnregister(ref IReadOnlyList<string> __0) => RewriteListenerPath(ref __0);

    private static bool RewriteListenerPath(ref IReadOnlyList<string> path)
    {
        if (Guard.Disabled || path == null || path.Count == 0 || !(Layout.IsOurs(path[0]) || path[0] == Layout.SearchKey)) return true;
        if (SettingsFeed.IsOwnPage(path)) return false;
        path = SettingsFeed.RealPath(path);
        return true;
    }

    // A click on a category button. Clicking Advanced folds or unfolds the folder and stays on the current page.
    private static bool BeforeCategoryPressed(SetDataFeedCategory __instance)
    {
        if (Guard.Disabled) return true;
        bool handled = false;
        Guard.Run("opening the Advanced folder", () => handled = AdvancedFolder.TryToggle(__instance.View.Target, __instance.CategoryPath));
        return !handled;
    }

    // The same click if the screen navigates through the view instead (in case the button isn't a SetDataFeedCategory).
    private static bool BeforeSetCategoryPath(DataFeedViewBase __instance, IEnumerable<string> path)
    {
        if (Guard.Disabled || path == null) return true;
        bool handled = false;
        Guard.Run("opening the Advanced folder", () => handled = AdvancedFolder.TryToggle(__instance, path.ToList()));
        return !handled;
    }

    private static bool BeforeOpenSubCategory(DataFeedViewBase __instance, IEnumerable<string> subpath)
    {
        if (Guard.Disabled || subpath == null) return true;
        bool handled = false;
        Guard.Run("opening the Advanced folder", () => handled = AdvancedFolder.TryToggle(__instance, __instance.Path.Concat(subpath).ToList()));
        return !handled;
    }

    // A button or row was made or refreshed. A Settings category button is folded to match the folder, made short
    // enough for the whole list to fit, and given hover text for the More Information panel (and the screen gets its
    // search box); a setting row gets its pin button. Hooked on the view's virtual FeedItemAdded/FeedItemUpdated
    // rather than DataFeedItemMappingManager.AddItem, a one-line wrapper the JIT can inline into its caller, which
    // would skip the patch.
    private static void AfterItemChanged(RootCategoryView __instance, DataFeedItem item)
    {
        if (Guard.Disabled || item == null || __instance.Feed.Target is not SettingsDataFeed) return;
        var view = __instance;
        if (!RootCategoryView.IsRootItem(item))
        {
            Guard.Run("adding a pin button", () => PinButtons.Attach(view, item));
            return;
        }
        Guard.Run("folding the Advanced categories", () =>
        {
            AdvancedFolder.Apply(view);
            CategoryRows.Apply(view);
            CategoryHover.Apply(view);
            SearchBox.Ensure(view);
            LayoutLog.Once(view);
        });
    }
}
