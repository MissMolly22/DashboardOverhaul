using System;
using System.Collections.Generic;
using FrooxEngine;
using HarmonyLib;

namespace SettingsTabOverhaul;

// Checks, before anything is patched, that every engine member the mod touches still exists. We compile against
// publicized assemblies, so code like `manager._items` reads a private field directly. If a Resonite update renames
// it, nothing fails at build time: the method using it throws the first time it runs. Checking up front by name turns
// that into one clear log line and a clean "stay off".
internal static class EngineCheck
{
    public static readonly Type[] EnumerateParameters = [typeof(IReadOnlyList<string>), typeof(IReadOnlyList<string>), typeof(string), typeof(object)];
    public static readonly Type[] ListenParameters =
        [typeof(IReadOnlyList<string>), typeof(IReadOnlyList<string>), typeof(string), typeof(DataFeedUpdateHandler), typeof(object)];
    public static readonly Type[] UnregisterParameters =
        [typeof(IReadOnlyList<string>), typeof(IReadOnlyList<string>), typeof(string), typeof(DataFeedUpdateHandler)];

    public static List<string> FindMissingMembers()
    {
        var missing = new List<string>();
        void Method(Type type, string name, Type[] parameters)
        {
            if (AccessTools.DeclaredMethod(type, name, parameters) == null) missing.Add($"{type.Name}.{name}()");
        }
        void Field(Type type, string name)
        {
            if (AccessTools.DeclaredField(type, name) == null) missing.Add($"{type.Name}.{name}");
        }

        Method(typeof(SettingsDataFeed), "Enumerate", EnumerateParameters);
        Method(typeof(SettingsDataFeed), "PathSegmentName", [typeof(string), typeof(int)]);
        Method(typeof(SettingsDataFeed), "ListenToUpdates", ListenParameters);
        Method(typeof(SettingsDataFeed), "UnregisterListener", UnregisterParameters);
        if (AccessTools.DeclaredMethod(typeof(SettingsDataFeed), "EnumerateSettingProperties") == null)
            missing.Add("SettingsDataFeed.EnumerateSettingProperties()");
        Method(typeof(DataFeedViewBase), "SetCategoryPath", [typeof(IEnumerable<string>)]);
        Method(typeof(DataFeedViewBase), "OpenSubCategory", [typeof(IEnumerable<string>)]);
        Method(typeof(SetDataFeedCategory), "Pressed", [typeof(IButton), typeof(ButtonEventData)]);
        Field(typeof(SetDataFeedCategory), "View");
        Field(typeof(SetDataFeedCategory), "CategoryPath");
        Method(typeof(RootCategoryView), "FeedItemAdded", [typeof(DataFeedItem)]);
        Method(typeof(RootCategoryView), "FeedItemUpdated", [typeof(DataFeedItem)]);
        Method(typeof(DataFeedItemMappingManager), "UpdateItem", [typeof(DataFeedItem)]);
        if (AccessTools.DeclaredField(typeof(DataFeedItemMappingManager), "_items")?.FieldType !=
            typeof(Dictionary<string, DataFeedItemMappingManager.ItemData>))
            missing.Add("DataFeedItemMappingManager._items");
        Field(typeof(RootCategoryView), "CategoryManager");
        Field(typeof(RootCategoryView), "ItemsManager");
        Method(typeof(DataFeedViewBase), "ForceRegenerate", []);
        if (AccessTools.DeclaredEvent(typeof(DataFeedViewBase), "PathCategoryChanged") == null) missing.Add("DataFeedViewBase.PathCategoryChanged");
        if (AccessTools.DeclaredProperty(typeof(DataFeedItem), "Label")?.SetMethod == null) missing.Add("DataFeedItem.Label");
        Method(typeof(Settings), "GetSettingTypesInCategory", [typeof(string), typeof(List<Type>)]);
        Method(typeof(Settings), "GetCategories", [typeof(List<SettingCategoryInfo>)]);

        // The setting fields the Basic page picks out (named with nameof, so a removed one already fails the build;
        // this catches one that's still there but no longer a setting).
        foreach (var entry in Layout.Basic)
        {
            if (Layout.CategoryOf(entry.Type) == null) missing.Add(entry.Type.Name + " [SettingCategory]");
            foreach (var field in entry.Fields)
                if (AccessTools.DeclaredField(entry.Type, field)?.IsDefined(typeof(SettingPropertyAttribute), true) != true)
                    missing.Add($"{entry.Type.Name}.{field} [SettingProperty]");
        }
        return missing;
    }
}
