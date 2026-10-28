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
//   [Basic]                  the Basic Settings page, built from the real setting types
//   [Basic, ...]             a sub-page opened from Basic (the tracker list), answered by the real category
//   [Advanced]               only reached if the folder click wasn't caught (see AdvancedFolder): a page of links
//   [Advanced, X, ...]       the real path [X, ...]
//
// The feed can be read off the main thread (SupportsBackgroundQuerying), so nothing here touches slots.
internal static class SettingsFeed
{
    public static IAsyncEnumerable<DataFeedItem> Enumerate(SettingsDataFeed feed, IAsyncEnumerable<DataFeedItem> original,
        IReadOnlyList<string> path, IReadOnlyList<string> groupingKeys, string searchPhrase, object viewData)
    {
        if (path == null || path.Count == 0) return Root(feed, original, path ?? []);
        if (path[0] == Layout.BasicKey)
            return path.Count == 1 ? Yield(BuildBasic(path)) : feed.Enumerate(RealPath(path), groupingKeys, searchPhrase, viewData);
        if (path[0] == Layout.AdvancedKey)
            return path.Count == 1 ? Yield(BuildAdvancedPage(feed, path)) : feed.Enumerate(RealPath(path), groupingKeys, searchPhrase, viewData);
        return original;
    }

    // The engine path a path of ours stands for: [Advanced, X, ...] is [X, ...]; [Basic, sub, ...] is a sub-page of
    // one of the Basic setting types, which lives in that type's category.
    public static IReadOnlyList<string> RealPath(IReadOnlyList<string> path)
    {
        if (path.Count < 2) return path;
        if (path[0] == Layout.AdvancedKey) return path.Skip(1).ToList();
        if (path[0] != Layout.BasicKey) return path;
        var rest = path.Skip(1).ToList();
        // The sub-page's key names its setting type in every case seen so far ("TrackerSettings..."); otherwise fall
        // back to the only Basic type that has sub-pages at all.
        var type = Layout.Basic.Select(e => e.Type).FirstOrDefault(t => rest.Any(s => s.Contains(t.Name)))
                   ?? Layout.Basic.Select(e => e.Type).FirstOrDefault(HasSubPages)
                   ?? Layout.Basic[0].Type;
        return [Layout.CategoryOf(type) ?? Layout.BasicKey, .. rest];
    }

    private static bool HasSubPages(Type type) => type.GetFields().Any(f =>
        f.IsDefined(typeof(SettingSubcategoryListAttribute), true) || f.IsDefined(typeof(SettingSubcategoryEnumeratorAttribute), true));

    // Breadcrumb names for our path segments.
    public static string? SegmentName(string segment) => segment switch
    {
        Layout.BasicKey => Layout.BasicLabel,
        Layout.AdvancedKey => Layout.AdvancedLabel,
        _ => null,
    };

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
        var names = string.Join(", ", ["Volume", "Earmuff", "Movement", "Mouse", "Nameplates", "Notifications", "VR", "Trackers", "Field of view"]);
        item.InitBase(Layout.BasicKey, path, null!, Layout.BasicLabel, "The settings most people change: " + names + ".",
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

    private static string TypeName(IWorldElement element, Type type)
    {
        var key = "Settings." + type.Name;
        string? localized = null;
        try { localized = element.GetLocalized(key); }
        catch (Exception) { /* locale not loaded yet; the fallback below is close enough */ }
        if (!string.IsNullOrWhiteSpace(localized) && localized != key) return localized!;
        // "AudioInputDeviceSettings" -> "Audio Input Device"
        var name = type.Name.EndsWith("Settings") ? type.Name[..^"Settings".Length] : type.Name;
        return Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
    }

    // The Basic Settings page: each entry's items as the engine builds them for its own category page, cut down to the
    // named fields. Only plain data is built here; the UI comes from the screen's usual templates.
    private static List<DataFeedItem> BuildBasic(IReadOnlyList<string> path)
    {
        var items = new List<DataFeedItem>();
        Guard.Run("building the Basic Settings page", () =>
        {
            long order = 0;
            foreach (var entry in Layout.Basic)
            {
                var all = SettingsDataFeed.EnumerateSettingProperties(entry.Type, path).ToList();
                var kept = entry.Fields.Length == 0 ? all : OnlyFields(all, entry.Fields);
                if (kept == null)
                {
                    // The item keys don't look like we expect. Show the whole group rather than lose the setting.
                    ResoniteMod.Warn($"Couldn't find {string.Join(", ", entry.Fields)} among the {entry.Type.Name} items " +
                                     $"({string.Join(", ", all.Select(i => i.ItemKey))}); showing all of {entry.Type.Name}.");
                    kept = all;
                }
                var group = GroupHeader(entry, path);
                group.InitSorting(order++);
                items.Add(group);
                // Headings in our order; the items inside each keep the engine's own order.
                foreach (var item in kept)
                    if (!item.IsInGroup) item.InitSorting(order++);
                items.AddRange(kept);
            }
            if (SettingsTabOverhaul.Config?.GetValue(SettingsTabOverhaul.LogBasicItems) == true)
                foreach (var item in items)
                    ResoniteMod.Msg($"Basic item: {item.GetType().Name} key={item.ItemKey} path=[{Join(item.Path)}] " +
                                    $"group=[{Join(item.GroupingParameters)}] sort={item.SortingOrder}");
        });
        return items;
    }

    private static string Join(IReadOnlyList<string>? list) => list == null ? "" : string.Join(", ", list);

    // Headings (groups) plus the items for the wanted fields; null if none of the fields were found.
    private static List<DataFeedItem>? OnlyFields(List<DataFeedItem> items, string[] fields)
    {
        var kept = items.Where(i => i is DataFeedGroup || fields.Contains(LastSegment(i.ItemKey))).ToList();
        return kept.Any(i => i is not DataFeedGroup) ? kept : null;
    }

    // Item keys are dotted paths like "MovementSettings.UseSmoothTurn"; the field is the last part.
    private static string LastSegment(string key)
    {
        var cut = key.LastIndexOfAny(['.', '/', ':']);
        return cut < 0 ? key : key[(cut + 1)..];
    }

    // The heading for one setting type, made the way SettingsDataFeed.Enumerate makes it for a category page (the items
    // from EnumerateSettingProperties are grouped under the type's name). A whole group keeps the engine's Reset button;
    // a cut-down one doesn't, since resetting it would also reset the settings it leaves out.
    private static DataFeedGroup GroupHeader(Layout.Entry entry, IReadOnlyList<string> path)
    {
        var type = entry.Type;
        var resettable = entry.Fields.Length == 0 && Settings.TryGetActiveSetting(type)?.CanResetToDefault == true;
        var group = resettable ? new DataFeedResettableGroup() : new DataFeedGroup();
        group.InitBase(type.Name, path, null!, ("Settings." + type.Name).AsLocaleKey());
        if (group is DataFeedResettableGroup reset)
            reset.InitResetAction(field => field.ProxySettingAction(type, "ResetToDefault"));
        return group;
    }

    // Fallback page for [Advanced]: links to every real category, described like the buttons.
    private static List<DataFeedItem> BuildAdvancedPage(SettingsDataFeed feed, IReadOnlyList<string> path)
    {
        var items = new List<DataFeedItem>();
        Guard.Run("building the Advanced Settings page", () =>
        {
            var categories = new List<SettingCategoryInfo>();
            Settings.GetCategories(categories);
            foreach (var info in categories.OrderBy(c => c.OrderOffset))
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
