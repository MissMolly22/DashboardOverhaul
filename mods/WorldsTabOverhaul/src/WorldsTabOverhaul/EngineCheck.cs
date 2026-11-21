using System;
using System.Collections.Generic;
using FrooxEngine;
using FrooxEngine.UIX;
using HarmonyLib;
using SkyFrost.Base;

namespace WorldsTabOverhaul;

// Checks, before anything is patched, that every engine member the mod touches still exists with the type we expect.
// We compile against publicized assemblies, so a renamed private member would only fail the first time it's used;
// checking up front turns that into one clear log line and a clean "stay off".
internal static class EngineCheck
{
    private static readonly (Type Owner, string Name, Type Type)[] Fields =
    [
        (typeof(LegacyWorldThumbnailItem), "_detailRoot", typeof(SyncRef<RectTransform>)),
        (typeof(LegacyWorldThumbnailItem), "_counterText", typeof(SyncRef<Text>)),
        (typeof(LegacyWorldListManager), "OwnWorlds", typeof(Sync<bool>)),
        (typeof(LegacyWorldListManager), "ShowLocallySavedWorlds", typeof(Sync<bool>)),
        (typeof(LegacyWorldListManager), "ShowPublishedWorlds", typeof(Sync<bool>)),
        (typeof(LegacyWorldListManager), "_localWorlds", typeof(List<FrooxEngine.Store.Record>)),
        (typeof(LegacyWorldListManager), "_worldsDirty", typeof(bool)),
        (typeof(LegacyWorldListManager), "_parametersChanged", typeof(bool)),
        (typeof(LegacyWorldListManager), "SkipItems", typeof(Sync<int>)),
        (typeof(LegacyWorldListManager), "SearchTerm", typeof(Sync<string>)),
        (typeof(LegacyWorldListManager), "ByOwner", typeof(Sync<string>)),
        (typeof(AxisMultiViewportPanner), "ViewportIndex", typeof(Sync<int>)),
        (typeof(LegacyWorldDetail), "_leftDetailsRoot", typeof(SyncRef<Slot>)),
        (typeof(LegacyWorldDetail), "_selectedItem", typeof(object)),
        (typeof(Workspace), "_unsavedChanges", typeof(Sync<bool>)),
    ];

    private static readonly (Type Owner, string Name, Type[]? Parameters)[] Methods =
    [
        (typeof(LegacyWorldThumbnailItem), "UpdateInfo",
            [typeof(FrooxEngine.Store.Record), typeof(IReadOnlyList<SessionInfo>), typeof(IReadOnlyList<World>)]),
        (typeof(LegacyWorldListManager), "OnChanges", []),
        (typeof(LegacyWorldDetail), "UpdateSelected", []),
        (typeof(LegacyWorldDetail), "SetupStyle", [typeof(UIBuilder)]),
        (typeof(WorldFilterFacetPreset), "Build", [typeof(Facet), typeof(Slot), typeof(int?)]),
        (typeof(FacetPreset), "OnLoading", null),
        (typeof(LocaleResource), "Format", [typeof(string), typeof(Dictionary<string, object>), typeof(bool)]),
        (typeof(Workspace), "SaveChanges", []),
    ];

    public static List<string> FindMissingMembers()
    {
        var missing = new List<string>();
        foreach (var (owner, name, type) in Fields)
            if (AccessTools.DeclaredField(owner, name)?.FieldType != type) missing.Add($"{owner.Name}.{name}");
        foreach (var (owner, name, parameters) in Methods)
            if (AccessTools.DeclaredMethod(owner, name, parameters) == null) missing.Add($"{owner.Name}.{name}()");
        return missing;
    }
}
