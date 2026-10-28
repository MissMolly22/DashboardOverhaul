using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Elements.Core;
using FrooxEngine;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// What the Settings screen is shown. The screen is a RootCategoryView reading SettingsDataFeed: it asks the feed for
// the root path (the category buttons on the left) and for the open path (the page on the right). We wrap the feed's
// answer (FeedPatches.AfterEnumerate):
//
//   []                       our two buttons first, then the real categories, each described by what's inside it
//   [Basic]                  the Basic Settings page, built from the pinned settings (Pins)
//   [Basic, ...]             a sub-page opened from Basic (the tracker list), answered by the real category
//   [Advanced]               only reached if the folder click wasn't caught (see AdvancedFolder): a page of links
//   [Advanced, X, ...]       the real path [X, ...]
//   [Search, "q:text"]       the search results page (SearchFeed)
//   [Search, "q:text", ...]  a sub-page opened from the results, answered by the real category
//
// The feed can be read off the main thread (SupportsBackgroundQuerying), so nothing here touches slots.
internal static class SettingsFeed
{
    public static IAsyncEnumerable<DataFeedItem> Enumerate(SettingsDataFeed feed, IAsyncEnumerable<DataFeedItem> original,
        IReadOnlyList<string> path, IReadOnlyList<string> groupingKeys, string searchPhrase, object viewData)
    {
        if (path == null || path.Count == 0) return Root(feed, original, path ?? []);
        if (IsOwnPage(path))
        {
            if (path[0] == Layout.BasicKey) return Yield(BuildBasic(feed, path));
            if (path[0] == Layout.AdvancedKey) return Yield(BuildAdvancedPage(feed, path));
            return Yield(SearchFeed.Build(feed, path));
        }
        if (Layout.IsOurs(path[0]) || path[0] == Layout.SearchKey)
            return feed.Enumerate(RealPath(path), groupingKeys, searchPhrase, viewData);
        return original;
    }

    // A page the mod builds itself (rather than one it hands on to a real category).
    public static bool IsOwnPage(IReadOnlyList<string> path) => path.Count > 0 && (path[0] == Layout.SearchKey
        ? path.Count <= 2
        : Layout.IsOurs(path[0]) && path.Count == 1);

    // The engine path a path of ours stands for: [Advanced, X, ...] is [X, ...]; a sub-page opened from Basic or the
    // search results ([Basic, sub, ...] or [Search, query, sub, ...]) lives in its setting type's category.
    public static IReadOnlyList<string> RealPath(IReadOnlyList<string> path)
    {
        if (path.Count < 2) return path;
        if (path[0] == Layout.AdvancedKey) return path.Skip(1).ToList();
        List<string> rest;
        if (path[0] == Layout.BasicKey) rest = path.Skip(1).ToList();
        else if (path[0] == Layout.SearchKey && path.Count > 2) rest = path.Skip(2).ToList();
        else return path;
        // The sub-page's key is "<setting type>.<member>" ("TrackerSettings.Trackers").
        var type = SettingTypes.ByName(rest[0].Split('.')[0])
                   ?? Layout.Basic.Select(e => e.Type).FirstOrDefault(HasSubPages)
                   ?? Layout.Basic[0].Type;
        return [Layout.CategoryOf(type) ?? Layout.BasicKey, .. rest];
    }

    private static bool HasSubPages(Type type) => type.GetFields().Any(f =>
        f.IsDefined(typeof(SettingSubcategoryListAttribute), true) || f.IsDefined(typeof(SettingSubcategoryEnumeratorAttribute), true));

    // Breadcrumb names for our path segments.
    public static string? SegmentName(string segment)
    {
        if (segment.StartsWith(Layout.QueryPrefix)) return "“" + segment[Layout.QueryPrefix.Length..] + "”";
        return segment switch
        {
            Layout.BasicKey => Layout.BasicLabel,
            Layout.AdvancedKey => Layout.AdvancedLabel,
            Layout.SearchKey => Layout.SearchLabel,
            _ => null,
        };
    }

    private static async IAsyncEnumerable<DataFeedItem> Root(SettingsDataFeed feed, IAsyncEnumerable<DataFeedItem> original,
        IReadOnlyList<string> path)
    {
        yield return BasicCategory(path);
        yield return AdvancedCategory(path);
        await foreach (var item in original)
        {
            Guard.Run("describing a settings category", () => DescribeCategory(feed, item));
            yield return item;
        }
    }

    private static async IAsyncEnumerable<DataFeedItem> Yield(List<DataFeedItem> items)
    {
        foreach (var item in items) yield return item;
        await System.Threading.Tasks.Task.CompletedTask;
    }

    public static DataFeedCategory BasicCategory(IReadOnlyList<string> path)
    {
        var item = new DataFeedCategory();
        item.InitBase(Layout.BasicKey, path, null!, Layout.BasicLabel,
            "The settings you change most, on one page. Click the thumbtack on any setting to add it here or take it off.",
            OfficialAssets.Graphics.Icons.Dash.Settings);
        item.InitSorting(Layout.BasicOrder);
        return item;
    }

    public static DataFeedCategory AdvancedCategory(IReadOnlyList<string> path)
    {
        var item = new DataFeedCategory();
        var label = (AdvancedFolder.Expanded ? "▾ " : "▸ ") + Layout.AdvancedLabel;
        item.InitBase(Layout.AdvancedKey, path, null!, label, "Every settings category. Click to show or hide them.",
            OfficialAssets.Graphics.Icons.Dash.Folder);
        item.InitSorting(Layout.AdvancedOrder);
        return item;
    }

    // Each real category button gets a description listing the groups of settings inside it, which the screen's
    // "More Information" panel shows on hover; and its label is indented so it reads as part of the Advanced folder.
    private static void DescribeCategory(SettingsDataFeed feed, DataFeedItem item)
    {
        if (item is not DataFeedCategory || !item.IsRootItem || Layout.IsOurs(item.ItemKey)) return;
        if (string.IsNullOrEmpty(item.Description.content))
        {
            var description = Contents(feed, item.ItemKey);
            if (description != null) item.InitDescription(description);
        }
        var label = item.Label;
        if (label.format == null)
            item.Label = new LocaleString(label.content, "    {0}", label.isLocaleKey, label.isContinuous, label.arguments);
    }

    // "• OS Settings<br>• Debug<br>• Legacy Features" for Misc, in the user's language where the game has it.
    public static string? Contents(IWorldElement element, string category)
    {
        var types = Layout.TypesIn(category);
        if (types.Count == 0) return null;
        var text = new StringBuilder();
        foreach (var type in types)
        {
            if (text.Length > 0) text.Append("<br>");
            text.Append("• ").Append(TypeName(element, type));
        }
        return text.ToString();
    }

    public static string TypeName(IWorldElement element, Type type)
    {
        var localized = Localized(element, "Settings." + type.Name);
        if (localized != null) return localized;
        // "AudioInputDeviceSettings" -> "Audio Input Device"
        var name = type.Name.EndsWith("Settings") ? type.Name[..^"Settings".Length] : type.Name;
        return Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
    }

    // A locale key in the user's language, or null if the game has no text for it.
    public static string? Localized(IWorldElement element, string key)
    {
        string? localized = null;
        try { localized = element.GetLocalized(key); }
        catch (Exception) { /* locale not loaded yet; callers fall back */ }
        return !string.IsNullOrWhiteSpace(localized) && localized != key ? localized : null;
    }

    // An item label as the user sees it.
    public static string Text(IWorldElement element, LocaleString label) =>
        (label.isLocaleKey ? Localized(element, label.content) : null) ?? label.content ?? "";

    // The Basic Settings page: the pinned settings, grouped under their usual headings. Groups come in the order their
    // first setting was pinned; inside a group the engine's own order is kept. Only plain data is built here; the UI
    // comes from the screen's usual templates.
    private static List<DataFeedItem> BuildBasic(IWorldElement element, IReadOnlyList<string> path)
    {
        var items = new List<DataFeedItem>();
        Guard.Run("building the Basic Settings page", () =>
        {
            var keys = Pins.Keys();
            var pinned = new HashSet<string>(keys);
            long order = 0;
            var types = keys.Select(SettingTypes.OfKey).OfType<Type>().Distinct();
            foreach (var type in types)
            {
                var all = SettingsDataFeed.EnumerateSettingProperties(type, path).ToList();
                var kept = all.Where(i => pinned.Contains(i.ItemKey)).ToList();
                if (kept.Count == 0) continue;
                AddGroup(items, type, kept, kept.Count == all.Count, path, ("Settings." + type.Name).AsLocaleKey(), ref order);
            }
            if (items.Count == 0)
                items.Add(new DataFeedLabel("SettingsTabOverhaul.Empty", path, null!,
                    "<i>Nothing pinned yet. Click the thumbtack on any setting to add it here.</i>"));
            if (SettingsTabOverhaul.Config?.GetValue(SettingsTabOverhaul.LogBasicItems) == true)
                foreach (var item in items)
                    ResoniteMod.Msg($"Basic item: {item.GetType().Name} key={item.ItemKey} path=[{Join(item.Path)}] " +
                                    $"group=[{Join(item.GroupingParameters)}] sort={item.SortingOrder}");
        });
        return items;
    }

    private static string Join(IReadOnlyList<string>? list) => list == null ? "" : string.Join(", ", list);

    // One setting type's heading and items, sorted after what's already there. Headings are made the way
    // SettingsDataFeed.Enumerate makes them for a category page (the items from EnumerateSettingProperties are grouped
    // under the type's name). A whole group keeps the engine's Reset button; a cut-down one doesn't, since resetting
    // it would also reset the settings it leaves out.
    public static void AddGroup(List<DataFeedItem> items, Type type, List<DataFeedItem> kept, bool whole,
        IReadOnlyList<string> path, LocaleString label, ref long order)
    {
        var resettable = whole && Settings.TryGetActiveSetting(type)?.CanResetToDefault == true;
        var group = resettable ? new DataFeedResettableGroup() : new DataFeedGroup();
        group.InitBase(type.Name, path, null!, label);
        if (group is DataFeedResettableGroup reset)
            reset.InitResetAction(field => field.ProxySettingAction(type, "ResetToDefault"));
        group.InitSorting(order++);
        items.Add(group);
        foreach (var item in kept)
            if (!item.IsInGroup) item.InitSorting(order++);
        items.AddRange(kept);
    }

    // Fallback page for [Advanced]: links to every real category, described like the buttons.
    private static List<DataFeedItem> BuildAdvancedPage(SettingsDataFeed feed, IReadOnlyList<string> path)
    {
        var items = new List<DataFeedItem>();
        Guard.Run("building the Advanced Settings page", () =>
        {
            foreach (var info in SettingTypes.Categories())
            {
                var item = new DataFeedCategory();
                item.InitBase(info.Key, path, null!, ("Settings.Category." + info.Key).AsLocaleKey(),
                    Contents(feed, info.Key) ?? "", info.Icon);
                item.InitSorting(info.OrderOffset);
                items.Add(item);
            }
        });
        return items;
    }
}
