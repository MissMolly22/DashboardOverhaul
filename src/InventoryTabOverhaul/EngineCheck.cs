using System;
using System.Collections.Generic;
using FrooxEngine;
using FrooxEngine.UIX;
using HarmonyLib;

namespace InventoryTabOverhaul;

// Checks, before anything is patched, that every engine member the mod touches still exists with the type we expect.
// We compile against publicized assemblies, so code like `browser._buttonsRoot` reads a private field directly. If a
// Resonite update renames it, nothing fails at build time: the method using it throws the first time it runs.
// Checking up front by name turns that into one clear log line and a clean "stay off".
internal static class EngineCheck
{
    private static readonly (Type Owner, string Name, Type Type)[] Fields =
    [
        (typeof(BrowserDialog), "_buttonsRoot", typeof(SyncRef<Slot>)),
        (typeof(BrowserDialog), "_pathRoot", typeof(SyncRef<Slot>)),
        (typeof(BrowserDialog), "_swapper", typeof(SyncRef<SlideSwapRegion>)),
        (typeof(BrowserDialog), "_folderGrid", typeof(SyncRef<GridLayout>)),
        (typeof(BrowserDialog), "_itemGrid", typeof(SyncRef<GridLayout>)),
        (typeof(InventoryBrowser), "_addNewButton", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_deleteButton", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_inventoriesButton", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_shareButton", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_unshareButton", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_copyLink", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_addCurrentAvatar", typeof(SyncRef<Button>)),
        (typeof(InventoryBrowser), "_lastSpecialItemType", typeof(Sync<InventoryBrowser.SpecialItemType>)),
        (typeof(InventoryBrowser), "_currentOwnerId", typeof(Sync<string>)),
        (typeof(InventoryBrowser), "_removeConfirm", typeof(InventoryItemUI)),
        (typeof(InventoryBrowser), "_unpublishConfirm", typeof(InventoryItemUI)),
        (typeof(InventoryItemUI), "Item", typeof(FrooxEngine.Store.Record)),
        (typeof(InventoryItemUI), "Directory", typeof(RecordDirectory)),
        (typeof(RecordDirectory), "subdirectories", typeof(List<RecordDirectory>)),   // search results (Search.ShowResults)
        (typeof(RecordDirectory), "records", typeof(List<FrooxEngine.Store.Record>)),   // moving items (Mover)
    ];

    private static readonly (Type Owner, string Name, Type[] Parameters)[] Methods =
    [
        (typeof(InventoryBrowser), "OnItemSelected", [typeof(BrowserItem), typeof(BrowserItem)]),
        (typeof(InventoryBrowser), "OnChanges", []),
        (typeof(InventoryBrowser), "OnCommonUpdate", []),
        (typeof(InventoryBrowser), "OnDispose", []),
        (typeof(InventoryBrowser), "Open", [typeof(RecordDirectory), typeof(SlideSwapRegion.Slide)]),
        (typeof(InventoryBrowser), "GoUp", [typeof(int)]),
        (typeof(InventoryBrowser), "CreateDirectory", [typeof(string), typeof(string).MakeByRefType()]),
        (typeof(InventoryBrowser), "SaveItemFromGrabber", [typeof(Grabber)]),
        (typeof(InventoryBrowser), "GetItemWorldUri", [typeof(InventoryItemUI)]),
        (typeof(InventoryBrowser), "OnSetFavorite", [typeof(IButton), typeof(ButtonEventData), typeof(SkyFrost.Base.FavoriteEntity)]),
        (typeof(InventoryBrowser), "ShowInventoryOwners", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "DeleteItem", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "OnEquipAvatar", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "AddCurrentAvatar", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "OnOpenWorld", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "Share", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "Unshare", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "OnSpawnFacet", [typeof(IButton), typeof(ButtonEventData)]),
        (typeof(InventoryBrowser), "UpdateDirectoryItems", [typeof(UIBuilder), typeof(GridLayout), typeof(GridLayout)]),
        (typeof(InventoryBrowser), "ProcessItem", [typeof(InventoryItemUI)]),
        (typeof(InventoryBrowser), "ReprocessItems", []),
        (typeof(BrowserDialog), "SetPath", [typeof(List<string>)]),
        (typeof(InventoryItemUI), "Open", []),
        (typeof(Canvas), "GetIntersectingTransformsIntern", [typeof(Elements.Core.float2).MakeByRefType(), typeof(List<RectTransform>)]),
        (typeof(RecordDirectory), "GetSubdirectoryAtPath", [typeof(string)]),
        (typeof(RecordDirectory), "DeleteSubdirectory", [typeof(RecordDirectory)]),
        (typeof(RecordDirectory), "GetRelativePath", [typeof(bool)]),
    ];

    public static List<string> FindMissingMembers()
    {
        var missing = new List<string>();
        foreach (var (owner, name, type) in Fields)
        {
            var field = AccessTools.DeclaredField(owner, name);
            if (field == null || field.FieldType != type) missing.Add($"{owner.Name}.{name} ({type.Name})");
        }
        foreach (var (owner, name, parameters) in Methods)
            if (AccessTools.DeclaredMethod(owner, name, parameters) == null) missing.Add($"{owner.Name}.{name}()");
        if (AccessTools.DeclaredProperty(typeof(InventoryBrowser), "CurrentDirectory") == null) missing.Add("InventoryBrowser.CurrentDirectory");
        if (AccessTools.DeclaredConstructor(typeof(RecordDirectory), [typeof(Engine), typeof(List<RecordDirectory>), typeof(List<FrooxEngine.Store.Record>)]) == null)
            missing.Add("RecordDirectory(Engine, List, List)");
        if (AccessTools.DeclaredMethod(typeof(RecordManager), "SaveRecord") == null) missing.Add("RecordManager.SaveRecord");
        if (AccessTools.DeclaredProperty(typeof(RecordDirectory), "ChildRecordPath") == null) missing.Add("RecordDirectory.ChildRecordPath");
        if (AccessTools.DeclaredField(typeof(Button), "PassThroughVerticalMovement") == null) missing.Add("Button.PassThroughVerticalMovement");
        if (AccessTools.DeclaredProperty(typeof(InventoryBrowser), "SelectedInventoryItem") == null) missing.Add("InventoryBrowser.SelectedInventoryItem");
        return missing;
    }
}
