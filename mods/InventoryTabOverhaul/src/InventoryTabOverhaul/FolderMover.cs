using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;
using SkyFrost.Base;
using Record = FrooxEngine.Store.Record;

namespace InventoryTabOverhaul;

// Moves and renames folders, and renames items.
//
// The cloud has no "move folder": a folder is a record of its own, and everything inside it stores the folder's path.
// Renaming a folder changes that path too, so a rename is a move to the same place under a new name. Rather than
// editing the folder's own record and every record inside it in some order (which leaves things pointing at a folder
// that doesn't exist yet, or no longer exists, if anything is interrupted), a move is done so that every item always
// sits in a folder that exists:
//
//   1. Everything inside the folder is loaded fresh from the cloud (a move must not miss anything).
//   2. A new folder is made at the destination (same name or the new one, same public/private setting), then each
//      item and shared link is moved into it with the game's own save (as Mover does for single items); subfolders are
//      handled the same way, one level at a time.
//   3. The old folder disappears from the inventory view straight away, and pins, recent folders and colours follow
//      the folder to its new path.
//   4. Only after every one of those saves has finished uploading does the old folder's record get deleted, and only
//      after the cloud confirms it's empty. Anything not confirmed is left where it is.
//
// If anything fails or the game is closed part way, nothing is lost: items already moved are in the new folder, the
// rest are still in the old one, and the game re-uploads any saved-but-not-yet-uploaded changes at the next login
// (RecordManager.LoadUnsyncedRecords). At worst an empty or partly emptied old folder is left to tidy up by hand.
internal static class FolderMover
{
    // What's happening right now, per browser, for the path bar ("Moving Avatars… 120 / 800"). Null when idle.
    private static readonly Dictionary<InventoryBrowser, string> Status = new();

    public static string? StatusOf(InventoryBrowser browser) => Status.TryGetValue(browser, out var text) ? text : null;

    public static bool Busy(InventoryBrowser browser) => Status.ContainsKey(browser);

    // Only one folder move at a time across every inventory window, so two windows can never move the same folder at
    // once (both would make a new folder and move the same items).
    public static bool AnyBusy => Status.Count > 0;

    // ---- checks --------------------------------------------------------------------------------------------------

    public static string? WhyNot(RecordDirectory folder, RecordDirectory? to, string name)
    {
        var from = folder.ParentDirectory;
        if (from == null || to == null) return "unknown folder";
        if (string.IsNullOrWhiteSpace(name)) return "the name is empty";
        if (name.Contains('\\') || name.Contains('/')) return "names can't contain / or \\";
        if (to.IsLink || !to.CanWrite || !from.CanWrite) return "not your inventory";
        if (to.OwnerId == "NONE") return "not a real folder";
        if (IsPublic(folder)) return PublicReason;
        if ((folder.EntryRecord?.OwnerId ?? folder.OwnerId) != to.OwnerId && !folder.IsLink) return "a different inventory";
        if (folder.IsLink && folder.LinkRecord.OwnerId != to.OwnerId) return "a different inventory";
        if (to == from && name == folder.Name) return "already there";
        // A rename that only changes capital letters would leave two folders whose paths differ only in case. If the
        // cloud matches paths without regard to case, the old one would show the moved items too, and deleting that
        // leftover with the game's Delete would delete them. So it's refused; renaming via a different name works.
        if (to == from && string.Equals(name, folder.Name, StringComparison.OrdinalIgnoreCase))
            return "only the capital letters would change; rename it to something else first, then to this";
        for (var check = to; check != null; check = check.ParentDirectory)
            if (check == folder) return "a folder can't go inside itself";
        if (to.CurrentLoadState != RecordDirectory.LoadState.NotLoaded &&
            to.Subdirectories.Any(d => d != folder && string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
            return $"there's already a folder called {name} there";
        return null;
    }

    // ---- items ---------------------------------------------------------------------------------------------------

    public static void RenameItem(InventoryBrowser browser, Record record, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == record.Name) return;
        browser.StartTask(async () =>
        {
            string old = record.Name;
            record.Name = name;
            var result = await browser.Engine.RecordManager.SaveRecord(record);
            if (!result.saved)
            {
                record.Name = old;
                Notice.Show(browser, "Couldn't rename it; try again after the folder refreshes.", colorX.Red);
            }
            Guard.Run("refreshing after a rename", () =>
            {
                if (browser.CurrentDirectory is { } here) browser.Open(here, SlideSwapRegion.Slide.None);
            });
        });
    }

    // ---- folders -------------------------------------------------------------------------------------------------

    // A public folder is reached by its path (other people's links to it, shared URLs), and a move or rename makes a new
    // folder at a new path, so those would stop working. So public folders aren't moved or renamed, and neither are
    // folders with a public folder somewhere inside (moving those moves the public one too). Shared links are single
    // records that point at a folder; moving one changes nothing for anyone else.
    public static bool IsPublic(RecordDirectory folder) =>
        !folder.IsLink && (folder.EntryRecord?.IsPublic == true || folder.DirectoryRecord?.IsPublic == true);

    private const string PublicReason = "it's public, and links to it would stop working";

    private static string PublicInsideReason(RecordDirectory inside) =>
        $"the public folder {Sorter.RawName(inside.Name)} is inside it, and links to that would stop working";

    public static void Rename(InventoryBrowser browser, RecordDirectory folder, string name)
    {
        if (folder.ParentDirectory is { } parent) Move(browser, folder, parent, name.Trim());
    }

    // ---- moving or renaming a big folder asks first -----------------------------------------------------------------

    // A move or rename makes a new folder and moves everything inside into it, so every item is uploaded again. Past
    // this many items, the path bar asks first (Confirm / Cancel) and nothing changes until you confirm.
    public const int AskOver = 20;

    public sealed record PendingMove(IReadOnlyList<RecordDirectory> Folders, RecordDirectory To, string? NewName, int Items,
        bool IsRename, Action? OnStart);

    private static readonly Dictionary<InventoryBrowser, PendingMove> Pending = new();

    public static PendingMove? PendingOf(InventoryBrowser browser) => Pending.TryGetValue(browser, out var pending) ? pending : null;

    // The Rename button.
    public static void AskRename(InventoryBrowser browser, RecordDirectory folder, string name)
    {
        if (folder.ParentDirectory is { } parent) AskMove(browser, [folder], parent, name.Trim());
    }

    // Dropping folders somewhere, or renaming one: first looks through everything inside (counting the items, and
    // refusing if there's a public folder in there), then moves straight away or, past AskOver items, asks.
    // `onStart` runs only once the move really starts.
    public static void AskMove(InventoryBrowser browser, IReadOnlyList<RecordDirectory> folders, RecordDirectory to,
        string? newName = null, Action? onStart = null)
    {
        if (folders.Count == 0) return;
        bool isRename = newName != null;
        if (AnyBusy)
        {
            Notice.Show(browser, "Please wait for the current folder move to finish.", colorX.Orange);
            return;
        }
        foreach (var folder in folders)
            if (WhyNot(folder, to, newName ?? folder.Name) is { } reason)
            {
                Notice.Show(browser, $"Can't {(isRename ? "rename" : "move")} {Sorter.RawName(folder.Name)}: {reason}.", colorX.Orange);
                return;
            }
        Pending.Remove(browser);
        var trees = folders.Where(f => !f.IsLink).ToList();
        if (trees.Count == 0)   // shared links are single records
        {
            onStart?.Invoke();
            MoveMany(browser, folders, to, newName);
            return;
        }
        string label = folders.Count == 1 ? Sorter.RawName(folders[0].Name) : $"{folders.Count} folders";
        Status[browser] = $"Checking {label}…";   // also keeps other moves out until it's done
        BrowserPatches.RedrawPathBar(browser);
        browser.StartTask(async () =>
        {
            int items = 0;
            RecordDirectory? publicOne = null;
            RecordDirectory? publicIn = null;
            try
            {
                foreach (var folder in trees)
                {
                    var scan = await Scan(browser, folder, label);
                    items += scan.Items;
                    if (scan.Public != null) { publicOne = scan.Public; publicIn = folder; break; }
                }
            }
            catch (Exception ex)
            {
                ResoniteMod.Warn($"Couldn't look through {label} before moving it: {ex}");
                Notice.Show(browser, $"Couldn't load {label} to check what's in it; try again.", colorX.Red);
                return;
            }
            finally
            {
                Status.Remove(browser);
                Guard.Run("refreshing the path bar", () => BrowserPatches.RedrawPathBar(browser));
            }
            if (publicOne != null)
                Notice.Show(browser, $"Can't {(isRename ? "rename" : "move")} {Sorter.RawName(publicIn!.Name)}: {PublicInsideReason(publicOne)}.", colorX.Orange);
            else if (items > AskOver)
            {
                Pending[browser] = new PendingMove(folders, to, newName, items, isRename, onStart);
                Guard.Run("asking before a move", () => BrowserPatches.RedrawPathBar(browser));
            }
            else
            {
                onStart?.Invoke();
                MoveMany(browser, folders, to, newName);
            }
        });
    }

    public static void Confirm(InventoryBrowser browser)
    {
        if (Pending.Remove(browser, out var pending))
        {
            pending.OnStart?.Invoke();
            MoveMany(browser, pending.Folders, pending.To, pending.NewName);
        }
        BrowserPatches.RedrawPathBar(browser);
    }

    // Nothing has changed yet, so cancelling just forgets the request.
    public static void Cancel(InventoryBrowser browser)
    {
        Pending.Remove(browser);
        BrowserPatches.RedrawPathBar(browser);
    }

    // Everything inside, loaded level by level: how many items there are (links to other people's folders count as one
    // item each and aren't looked into), and the first public folder among the folders inside (if any).
    private static async Task<(int Items, RecordDirectory? Public)> Scan(InventoryBrowser browser, RecordDirectory folder, string label)
    {
        int items = 0, folders = 0;
        var level = new List<RecordDirectory> { folder };
        while (level.Count > 0)
        {
            var next = new List<RecordDirectory>();
            foreach (var directory in level)
            {
                Status[browser] = $"Checking {label}… {++folders} folders, {items} items";
                Guard.Run("refreshing the path bar", () => BrowserPatches.RedrawPathBar(browser));
                await directory.EnsureFullyLoaded();
                if (directory.CurrentLoadState != RecordDirectory.LoadState.FullyLoaded)
                    throw new InvalidOperationException($"couldn't load {directory.Path}");
                items += directory.Records.Count;
                foreach (var sub in directory.Subdirectories)
                {
                    if (sub.IsLink) { items++; continue; }
                    if (IsPublic(sub)) return (items, sub);
                    next.Add(sub);
                }
            }
            level = next;
        }
        return (items, null);
    }

    public static void Move(InventoryBrowser browser, RecordDirectory folder, RecordDirectory to, string? newName = null) =>
        MoveMany(browser, [folder], to, newName);

    // Moves folders one after another (one move at a time per inventory browser).
    public static void MoveMany(InventoryBrowser browser, IReadOnlyList<RecordDirectory> folders, RecordDirectory to, string? newName = null)
    {
        if (folders.Count == 0) return;
        if (AnyBusy)
        {
            Notice.Show(browser, "Please wait for the current folder move to finish.", colorX.Orange);
            return;
        }
        foreach (var folder in folders)
            if (WhyNot(folder, to, newName ?? folder.Name) is { } reason)
            {
                Notice.Show(browser, $"Can't move {Sorter.RawName(folder.Name)}: {reason}.", colorX.Orange);
                return;
            }
        Status[browser] = "Preparing to move…";
        browser.StartTask(async () =>
        {
            try
            {
                await to.EnsureFullyLoaded();
                foreach (var folder in folders)
                {
                    string name = newName ?? folder.Name;
                    if (WhyNot(folder, to, name) is { } late)
                    {
                        Notice.Show(browser, $"Can't move {Sorter.RawName(folder.Name)}: {late}.", colorX.Orange);
                        continue;
                    }
                    var from = folder.ParentDirectory!;
                    if (folder.IsLink) await MoveLink(browser, folder, from, to, name);
                    else await MoveTree(browser, folder, from, to, name);
                }
            }
            catch (Exception ex)
            {
                ResoniteMod.Warn($"Moving folders stopped: {ex}");
                Notice.Show(browser, "A folder move stopped part way. Nothing was lost; see the log.", colorX.Red);
            }
            finally
            {
                Status.Remove(browser);
                Guard.Run("refreshing after a folder move", () =>
                {
                    if (browser.CurrentDirectory is { } here) browser.Open(here, SlideSwapRegion.Slide.None);
                    BrowserPatches.RedrawPathBar(browser);
                });
            }
        });
    }

    // A shared link is a single record, so it moves like an item.
    private static async Task MoveLink(InventoryBrowser browser, RecordDirectory link, RecordDirectory from, RecordDirectory to, string name)
    {
        var record = link.LinkRecord;
        string oldPath = record.Path, oldName = record.Name;
        record.Path = to.ChildRecordPath;
        record.Name = name;
        var result = await browser.Engine.RecordManager.SaveRecord(record);
        if (!result.saved)
        {
            record.Path = oldPath;
            record.Name = oldName;
            throw new InvalidOperationException("the link's record was not saved");
        }
        from.subdirectories.Remove(link);
        NotAnItem(to, record);
        to.subdirectories.Add(new RecordDirectory(record, to, browser.Engine));
        MoveMemory(link, from, to, name);
    }

    private static async Task MoveTree(InventoryBrowser browser, RecordDirectory folder, RecordDirectory from, RecordDirectory to, string name)
    {
        string label = Sorter.RawName(folder.Name);

        // 1. Load everything inside, fresh from the cloud.
        var tree = new List<RecordDirectory>();
        var level = new List<RecordDirectory> { folder };
        while (level.Count > 0)
        {
            foreach (var directory in level)
            {
                Status[browser] = $"Loading {label}… {tree.Count + 1} folders";
                await directory.EnsureFullyLoaded();
                if (directory.CurrentLoadState != RecordDirectory.LoadState.FullyLoaded)
                    throw new InvalidOperationException($"couldn't load {directory.Path}");
                tree.Add(directory);
            }
            level = level.SelectMany(d => d.Subdirectories.ToArray()).Where(d => !d.IsLink).ToList();
        }
        // A public folder inside would move too (to a new path), breaking links to it: nothing is changed.
        if (tree.Skip(1).FirstOrDefault(IsPublic) is { } inside)
        {
            Notice.Show(browser, $"Can't move {label}: {PublicInsideReason(inside)}.", colorX.Orange);
            return;
        }
        int total = tree.Sum(d => d.Records.Count + d.Subdirectories.Count(s => s.IsLink));
        int done = 0;

        // 2. Build the new folder and move the contents in, one level at a time.
        var uploads = new List<EngineRecordUploadTask>();
        async Task<RecordDirectory> CopyInto(RecordDirectory source, RecordDirectory parent, string newName)
        {
            var record = RecordHelper.CreateForDirectory<Record>(parent.OwnerId, parent.ChildRecordPath, newName);
            if (parent.DirectoryRecord != null) record.InheritPermissions(parent.DirectoryRecord);
            if (source.DirectoryRecord != null) record.IsPublic = source.DirectoryRecord.IsPublic;
            var saved = await browser.Engine.RecordManager.SaveRecord(record);
            if (!saved.saved) throw new InvalidOperationException($"couldn't create {newName}");
            if (saved.task != null) uploads.Add(saved.task);
            NotAnItem(parent, record);
            var made = new RecordDirectory(record, parent, browser.Engine);
            made.CurrentLoadState = RecordDirectory.LoadState.FullyLoaded;   // brand new and empty: nothing to load
            parent.subdirectories.Add(made);

            foreach (var item in source.Records.ToList())
            {
                Status[browser] = $"Moving {label}… {++done} / {total}";
                string oldPath = item.Path;
                source.records.Remove(item);
                item.Path = made.ChildRecordPath;
                var result = await browser.Engine.RecordManager.SaveRecord(item);
                if (!result.saved)
                {
                    item.Path = oldPath;
                    source.records.Add(item);
                    throw new InvalidOperationException($"couldn't save {item.Name}");
                }
                if (result.task != null) uploads.Add(result.task);
                made.TryAddRecord(item);
            }
            foreach (var link in source.Subdirectories.Where(d => d.IsLink).ToList())
            {
                Status[browser] = $"Moving {label}… {++done} / {total}";
                var linkRecord = link.LinkRecord;
                string oldPath = linkRecord.Path;
                linkRecord.Path = made.ChildRecordPath;
                var result = await browser.Engine.RecordManager.SaveRecord(linkRecord);
                if (!result.saved)
                {
                    linkRecord.Path = oldPath;
                    throw new InvalidOperationException($"couldn't save the link {link.Name}");
                }
                if (result.task != null) uploads.Add(result.task);
                NotAnItem(made, linkRecord);
                source.subdirectories.Remove(link);
                made.subdirectories.Add(new RecordDirectory(linkRecord, made, browser.Engine));
            }
            foreach (var sub in source.Subdirectories.Where(d => !d.IsLink).ToList())
                await CopyInto(sub, made, sub.Name);
            return made;
        }
        await CopyInto(folder, to, name);

        // 3. The old folder leaves the view; pins, recents and colours follow.
        from.subdirectories.Remove(folder);
        MoveMemory(folder, from, to, name);
        Guard.Run("refreshing after a folder move", () =>
        {
            if (browser.CurrentDirectory is { } here) browser.Open(here, SlideSwapRegion.Slide.None);
        });

        // 4. Wait for every upload, then delete the old folders the cloud confirms are empty (deepest first).
        Status[browser] = $"Uploading {label}… (keep Resonite open until All Synced)";
        await Task.WhenAll(uploads.Select(u => u.Task));
        int failed = uploads.Count(u => u.Failed);
        if (failed > 0)
        {
            ResoniteMod.Warn($"{failed} upload(s) failed while moving {folder.Path}; the old folder was kept.");
            Notice.Show(browser, $"Moved {label}, but {failed} upload(s) failed, so the old folder was kept. The game retries them at your next login.", colorX.Orange);
            return;
        }
        Status[browser] = $"Tidying up {label}…";
        int kept = 0;
        bool topKept = false;
        foreach (var old in Enumerable.Reverse(tree))
        {
            var contents = await browser.Cloud.Records.GetRecords<Record>(old.OwnerId, null, old.ChildRecordPath);
            if (contents.IsOK && contents.Entity.Count == 0 && old.DirectoryRecord != null)
                await browser.Engine.RecordManager.DeleteRecord(old.DirectoryRecord);
            else
            {
                kept++;
                if (old == folder) topKept = true;
            }
        }
        if (kept > 0)
        {
            // The old folder is still there (what's left in it keeps it), so it goes back in the view, loaded fresh
            // from the cloud when opened. That way you can see what's left in it, and nothing else can take its name.
            if (topKept && folder.DirectoryRecord != null &&
                !from.Subdirectories.Any(d => d.DirectoryRecord?.RecordId == folder.DirectoryRecord.RecordId))
            {
                from.subdirectories.Add(new RecordDirectory(folder.DirectoryRecord, from, browser.Engine));
                Guard.Run("showing the folder that was kept", () =>
                {
                    if (browser.CurrentDirectory == from) browser.Open(from, SlideSwapRegion.Slide.None);
                });
            }
            ResoniteMod.Warn($"Kept {kept} old folder(s) of {folder.Path} because the cloud didn't confirm they were empty.");
            Notice.Show(browser, $"Moved {label}. {kept} old folder(s) weren't confirmed empty, so they were kept; check them later.", colorX.Orange);
        }
        else ResoniteMod.Msg($"Moved {folder.Path} to {to.ChildRecordPath}\\{name}.");
    }

    // When any record is saved, the game's inventory browser adds it to its folder's item list (InventoryBrowser.
    // RecordManager_RecordSaved), even when it's a folder or a link, which would show up as a stray item tile. Folders
    // and links belong in the folder list, so take them back out.
    private static void NotAnItem(RecordDirectory parent, Record record) =>
        parent.records.RemoveAll(r => r.RecordId == record.RecordId && r.OwnerId == record.OwnerId);

    // Pinned and recent folders and folder colours are stored by path; move them with the folder.
    private static void MoveMemory(RecordDirectory folder, RecordDirectory from, RecordDirectory to, string name)
    {
        var oldPlace = BrowserPatches.PlaceOf(folder);
        var parentPlace = BrowserPatches.PlaceOf(to);
        if (oldPlace == null) return;
        string newPath = parentPlace == null ? name : parentPlace.Path + "\\" + name;
        Places.MovePath(oldPlace.OwnerId, oldPlace.Path, newPath);
    }
}
