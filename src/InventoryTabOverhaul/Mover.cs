using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;
using Record = FrooxEngine.Store.Record;

namespace InventoryTabOverhaul;

// Moves saved items between folders of the same inventory.
//
// The cloud has no "move" operation: every record stores the path of the folder it's in, so moving an item means
// changing its Path and saving it again. That's exactly how the game itself changes an existing record (Make
// Public/Private edits each record in place and calls RecordManager.SaveRecord), and SaveRecord does all the rest: it
// writes this computer's cache (so search and later sessions see the new place), queues the upload (the usual "All
// Synced" indicator), and tells every open inventory browser, which adds the item to the destination folder.
//
// Rules: both folders must be yours (or a group's you can write to) and in the same inventory, the destination can't
// be a shared (link) folder, and the item keeps its public/private setting (moving into a public folder doesn't
// publish it).
internal static class Mover
{
    // Why `record` can't go from `from` to `to`, or null if it can.
    public static string? WhyNot(Record record, RecordDirectory? from, RecordDirectory? to)
    {
        if (from == null || to == null) return "unknown folder";
        if (to == from) return "already there";
        if (to.IsLink) return "shared folders belong to someone else";
        if (!to.CanWrite || !from.CanWrite) return "not your inventory";
        if (to.OwnerId != record.OwnerId) return "a different inventory";
        if (to.OwnerId == "NONE") return "not a real folder";
        return null;
    }

    // Moves the items one after another, then redraws the folder once.
    public static void MoveItems(InventoryBrowser browser, IReadOnlyList<Record> records, RecordDirectory from, RecordDirectory to)
    {
        var movable = records.Where(r => WhyNot(r, from, to) == null).ToList();
        if (movable.Count == 0)
        {
            if (records.Count > 0) ResoniteMod.Msg($"Not moving: {WhyNot(records[0], from, to)}.");
            return;
        }
        browser.StartTask(async () =>
        {
            try
            {
                // Load the destination first, so the game's RecordSaved handler can add the items to it (it skips
                // folders that were never loaded, which would make them look missing until a later refresh).
                await to.EnsureFullyLoaded();
                int failed = 0;
                foreach (var record in movable)
                {
                    if (WhyNot(record, from, to) != null) continue;
                    if (!await MoveOne(browser, record, from, to)) failed++;
                }
                if (failed > 0)
                    NotificationMessage.SpawnTextMessage($"Couldn't move {failed} item(s); try again after the folder refreshes.", colorX.Red);
            }
            catch (Exception ex)
            {
                ResoniteMod.Warn($"Moving items failed: {ex}");
            }
            Guard.Run("refreshing after a move", () =>
            {
                if (browser.CurrentDirectory == from) browser.Open(from, SlideSwapRegion.Slide.None);
            });
        });
    }

    private static async Task<bool> MoveOne(InventoryBrowser browser, Record record, RecordDirectory from, RecordDirectory to)
    {
        string oldPath = record.Path;
        from.records.Remove(record);
        record.Path = to.ChildRecordPath;
        var result = await browser.Engine.RecordManager.SaveRecord(record);
        if (!result.saved)
        {
            // The local save was refused (a newer version of this record exists): put everything back.
            record.Path = oldPath;
            if (!from.records.Contains(record)) from.records.Add(record);
            return false;
        }
        ResoniteMod.Msg($"Moved {record.Name} from {oldPath} to {record.Path}.");
        return true;
    }

    // Deletes items and folders with the game's own deletes (what the Delete button does: RecordDirectory.DeleteItem,
    // and DeleteSubdirectory, which removes a folder with everything in it), then redraws the folder.
    public static void DeleteEntries(InventoryBrowser browser, IReadOnlyList<object> entries, RecordDirectory from)
    {
        if (!from.CanWrite) return;
        int deleted = 0;
        foreach (var entry in entries)
        {
            if (entry is Record record && from.DeleteItem(record)) deleted++;
            else if (entry is RecordDirectory folder && from.Subdirectories.Contains(folder))
            {
                from.DeleteSubdirectory(folder);
                deleted++;
            }
        }
        ResoniteMod.Msg($"Deleted {deleted} item(s)/folder(s) from {from.Path}.");
        browser.Open(from, SlideSwapRegion.Slide.None);
    }
}
