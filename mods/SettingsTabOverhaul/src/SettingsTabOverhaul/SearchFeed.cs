using System;
using System.Collections.Generic;
using System.Linq;
using FrooxEngine;

namespace SettingsTabOverhaul;

// The search results page, [Search, "q:text"]: every setting whose name contains the text, from every category,
// grouped under "Category · Group" headings in the screen's usual order. A group whose own name matches is shown
// whole. Matching ignores case and is done on the names as the user sees them (their language where the game has it).
//
// Runs on the feed's background thread like the rest of SettingsFeed: plain data only.
internal static class SearchFeed
{
    public static string Query(IReadOnlyList<string> path) =>
        path.Count > 1 && path[1].StartsWith(Layout.QueryPrefix) ? path[1][Layout.QueryPrefix.Length..].Trim() : "";

    public static List<DataFeedItem> Build(IWorldElement element, IReadOnlyList<string> path)
    {
        var items = new List<DataFeedItem>();
        Guard.Run("building the search results", () =>
        {
            var query = Query(path);
            if (query.Length == 0) return;
            long order = 0;
            foreach (var category in SettingTypes.Categories())
            {
                var categoryName = SettingsFeed.Localized(element, "Settings.Category." + category.Key) ?? category.Key;
                foreach (var type in Layout.TypesIn(category.Key))
                {
                    var groupName = SettingsFeed.TypeName(element, type);
                    var all = SettingsDataFeed.EnumerateSettingProperties(type, path).ToList();
                    var kept = Matches(groupName, query)
                        ? all
                        : all.Where(i => Matches(SettingsFeed.Text(element, i.Label), query)).ToList();
                    if (kept.Count == 0) continue;
                    SettingsFeed.AddGroup(items, type, kept, kept.Count == all.Count, path, categoryName + " · " + groupName, ref order);
                }
            }
            if (items.Count == 0)
                items.Add(new DataFeedLabel("SettingsTabOverhaul.NoResults", path, null!, $"<i>No settings match “{query}”.</i>"));
        });
        return items;
    }

    private static bool Matches(string text, string query) => text.Contains(query, StringComparison.OrdinalIgnoreCase);
}
