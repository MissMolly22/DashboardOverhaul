using System;
using System.Collections.Generic;
using System.Linq;
using FrooxEngine;

namespace SettingsTabOverhaul;

// Lookups over every setting type the Settings screen knows about, used by pinning and search. Item keys from
// SettingsDataFeed.EnumerateSettingProperties are "<setting type name>.<field path>", so the type is the part before
// the first dot.
internal static class SettingTypes
{
    private static readonly object Lock = new();
    private static readonly Dictionary<Type, HashSet<string>> KeysByType = [];

    // Every category, in the screen's order.
    public static List<SettingCategoryInfo> Categories()
    {
        var categories = new List<SettingCategoryInfo>();
        Settings.GetCategories(categories);
        return categories.OrderBy(c => c.OrderOffset).ToList();
    }

    public static IEnumerable<Type> All() => Categories().SelectMany(c => Layout.TypesIn(c.Key)).Distinct();

    public static Type? ByName(string name) => All().FirstOrDefault(t => t.Name == name);

    public static Type? OfKey(string key)
    {
        var dot = key.IndexOf('.');
        return dot <= 0 ? null : ByName(key[..dot]);
    }

    // The item keys a setting type's page shows (cached; the item objects themselves are cheap to make but not free).
    public static HashSet<string> KeysOf(Type type)
    {
        lock (Lock)
        {
            if (!KeysByType.TryGetValue(type, out var keys))
            {
                keys = [.. SettingsDataFeed.EnumerateSettingProperties(type, []).Select(i => i.ItemKey)];
                KeysByType[type] = keys;
            }
            return keys;
        }
    }

    // True for a key that names one setting (or a settings sub-list) on a category page: something that can be pinned.
    public static bool IsSettingKey(string? key) => key != null && OfKey(key) is { } type && KeysOf(type).Contains(key);
}
