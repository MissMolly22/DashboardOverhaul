using System;
using System.Collections.Generic;
using System.Linq;
using Elements.Assets;
using FrooxEngine;
using FrooxEngine.UIX;
using InventoryTabOverhaul.Storage;

namespace InventoryTabOverhaul;

// Orders the tiles of the open folder. The game adds tiles in the order the cloud lists them and never moves them;
// this only changes each tile's OrderOffset (the grid lays children out in that order), so nothing is rebuilt and
// switching the sort is instant. Folders and items are sorted separately, as they sit in separate grids.
//
//   Default       the game's order
//   Alphabetical  by name, ignoring rich-text tags and case
//   File Size     items largest first (folders by name: a folder's size isn't known without loading everything in it)
//   Types         items grouped Avatar, World, Facet, Tool, Gadget, Photo, Texture, Audio, Video, Other; then by name
//   Custom        your own order per folder, set by dragging in edit mode (Reorder); anything new goes at the end
internal static class Sorter
{
    public static string Label(SortMode mode) => mode switch
    {
        SortMode.FileSize => "File Size",
        _ => mode.ToString(),
    };

    public static void Apply(InventoryBrowser browser)
    {
        var directory = browser.CurrentDirectory;
        if (directory == null) return;
        var mode = Places.Sort;
        Order(browser._folderGrid.Target, directory, mode);
        Order(browser._itemGrid.Target, directory, mode);
    }

    private static void Order(GridLayout? grid, RecordDirectory directory, SortMode mode)
    {
        if (grid == null || grid.IsRemoved) return;
        var tiles = new List<(Slot Slot, InventoryItemUI? Item)>();
        foreach (var child in grid.Slot.Children) tiles.Add((child, child.GetComponent<InventoryItemUI>()));

        // Anything that isn't a folder or item tile (the Back button) stays in front, in its current order.
        var fixedTiles = tiles.Where(t => t.Item == null).Select(t => t.Slot).ToList();
        var items = tiles.Where(t => t.Item != null).Select(t => t.Item!).ToList();

        var gameOrder = new Dictionary<object, int>();
        for (int i = 0; i < directory.Subdirectories.Count; i++) gameOrder[directory.Subdirectories[i]] = i;
        for (int i = 0; i < directory.Records.Count; i++) gameOrder[directory.Records[i]] = i;
        int GameIndex(InventoryItemUI tile) =>
            gameOrder.TryGetValue((object?)tile.Item ?? tile.Directory!, out int index) ? index : int.MaxValue;

        IEnumerable<InventoryItemUI> sorted = mode switch
        {
            SortMode.Alphabetical => items.OrderBy(NameKey, StringComparer.OrdinalIgnoreCase),
            SortMode.FileSize => items.OrderByDescending(Size).ThenBy(NameKey, StringComparer.OrdinalIgnoreCase),
            SortMode.Types => items.OrderBy(t => t.Item != null ? (int)Kinds.Of(t.Item) : -1).ThenBy(NameKey, StringComparer.OrdinalIgnoreCase),
            SortMode.Custom => CustomRanked(items, directory, GameIndex),
            _ => items.OrderBy(GameIndex),
        };

        long offset = 0;
        foreach (var slot in fixedTiles) SetOrder(slot, offset++);
        foreach (var tile in sorted) SetOrder(tile.Slot, offset++);
    }

    // ---- custom order --------------------------------------------------------------------------------------------

    // Which folder a custom order belongs to: "owner|path below Inventory" ("owner|" for an inventory's top level).
    // Null for views that aren't a real folder (search results, the group list).
    public static string? FolderKey(RecordDirectory? directory)
    {
        if (directory == null || directory.OwnerId == "NONE") return null;
        if (BrowserPatches.PlaceOf(directory) is { } place) return place.Key;
        var root = directory.GetRootDirectory();
        return directory == root && !string.IsNullOrEmpty(root.OwnerId) ? root.OwnerId + "|" : null;
    }

    // A tile's id in a custom order: its record's id (folders by their folder or link record). Stable across sessions.
    public static string? IdOf(object entry) => entry switch
    {
        FrooxEngine.Store.Record record => record.RecordId,
        RecordDirectory folder => folder.EntryRecord?.RecordId,
        _ => null,
    };

    private static IEnumerable<InventoryItemUI> CustomRanked(List<InventoryItemUI> tiles, RecordDirectory directory, Func<InventoryItemUI, int> gameIndex)
    {
        var order = FolderKey(directory) is { } key ? Places.CustomOrder(key) : null;
        if (order == null) return tiles.OrderBy(gameIndex);
        var rank = new Dictionary<string, int>();
        for (int i = 0; i < order.Count; i++) rank[order[i]] = i;
        int Rank(InventoryItemUI tile) =>
            IdOf((object?)tile.Item ?? tile.Directory!) is { } id && rank.TryGetValue(id, out int r) ? r : int.MaxValue;
        return tiles.OrderBy(Rank).ThenBy(gameIndex);   // new things (not in the saved order) go last, in the game's order
    }

    // Puts `moving` just before or after `target` in the open folder's custom order and saves it. The starting point
    // is what's on screen now, so the first reorder in a folder keeps everything else where it was.
    public static void Reorder(InventoryBrowser browser, IReadOnlyList<object> moving, object target, bool after)
    {
        var directory = browser.CurrentDirectory;
        if (FolderKey(directory) is not { } key || IdOf(target) is not { } targetId) return;
        var movingIds = moving.Select(IdOf).OfType<string>().Where(id => id != targetId).ToList();
        if (movingIds.Count == 0) return;

        // Current on-screen order: folders, then items (each grid sorted by OrderOffset).
        var current = new List<string>();
        foreach (var grid in new[] { browser._folderGrid.Target, browser._itemGrid.Target })
        {
            if (grid == null || grid.IsRemoved) continue;
            foreach (var slot in grid.Slot.Children.OrderBy(s => s.OrderOffset))
                if (slot.GetComponent<InventoryItemUI>() is { } tile && IdOf((object?)tile.Item ?? tile.Directory!) is { } id)
                    current.Add(id);
        }
        var order = ReorderIds(current, movingIds, targetId, after);
        Places.SetCustomOrder(key, order);   // Changed → the folder re-sorts
    }

    // The pure part of Reorder (kept separate so it can be tested): `moving` (in their current relative order) taken
    // out and put back right before or after `target`.
    public static List<string> ReorderIds(IReadOnlyList<string> current, IReadOnlyList<string> moving, string target, bool after)
    {
        var movingSet = moving.ToHashSet();
        var block = current.Where(movingSet.Contains).ToList();
        block.AddRange(moving.Where(id => !current.Contains(id)));
        var rest = current.Where(id => !movingSet.Contains(id)).ToList();
        int at = rest.IndexOf(target);
        if (at < 0) return current.ToList();
        rest.InsertRange(after ? at + 1 : at, block);
        return rest;
    }

    private static void SetOrder(Slot slot, long offset)
    {
        if (slot.OrderOffset != offset) slot.OrderOffset = offset;
    }

    private static string NameKey(InventoryItemUI tile) => RawName(tile.ItemName);

    // The name as displayed, without rich-text tags (so "<color=red>Zebra" sorts under Z and is found by "zebra").
    public static string RawName(string? name)
    {
        name ??= "";
        return name.Contains('<') ? new StringRenderTree(name).GetRawString().Trim() : name.Trim();
    }

    private static long Size(InventoryItemUI tile) => tile.Item?.AssetManifest?.Sum(a => a.Bytes) ?? -1;
}
