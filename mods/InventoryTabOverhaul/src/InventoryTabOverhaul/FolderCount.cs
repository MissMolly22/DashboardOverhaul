using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FrooxEngine;
using ResoniteModLoader;

namespace InventoryTabOverhaul;

// How much a folder holds, counting everything in its subfolders too (for Details' "Contains" line). Shared links into
// other people's inventories count as one folder each but aren't looked into: what's in them isn't yours. Subfolders
// are loaded as needed (from this computer's cache when possible); a count is kept for a little while so clicking
// around doesn't reload anything.
internal static class FolderCount
{
    public sealed record Totals(int Folders, int Items);

    private const double KeepSeconds = 30;

    private static readonly Dictionary<RecordDirectory, (Totals Totals, DateTime At)> Done = new();
    private static readonly HashSet<RecordDirectory> Running = new();

    public static Totals? Of(RecordDirectory folder) =>
        Done.TryGetValue(folder, out var done) && (DateTime.UtcNow - done.At).TotalSeconds < KeepSeconds ? done.Totals : null;

    // Starts counting (unless it's already running); `done` is called in the browser's world once it's finished.
    public static void Start(InventoryBrowser browser, RecordDirectory folder, Action done)
    {
        if (!Running.Add(folder)) return;
        browser.StartTask(async () =>
        {
            try
            {
                var totals = await Count(folder);
                Done[folder] = (totals, DateTime.UtcNow);
                Running.Remove(folder);
                // Only when it worked, so a failure isn't retried over and over. A frame later, never straight away:
                // when everything inside is already loaded, the count finishes while the panel asking for it is still
                // being built, and redrawing it then would pull the panel out from under itself.
                browser.RunInUpdates(1, () => Guard.Run("showing a folder's count", done));
            }
            catch (Exception ex)
            {
                ResoniteMod.Debug($"Couldn't count what's in {folder.Path}: {ex.Message}");
            }
            finally
            {
                Running.Remove(folder);
            }
        });
    }

    private static async Task<Totals> Count(RecordDirectory folder)
    {
        int folders = 0, items = 0;
        var level = new List<RecordDirectory> { folder };
        while (level.Count > 0)
        {
            var next = new List<RecordDirectory>();
            foreach (var directory in level)
            {
                if (directory.CurrentLoadState != RecordDirectory.LoadState.FullyLoaded)
                {
                    if (!await directory.TryLocalCacheLoad()) await directory.EnsureFullyLoaded();
                }
                items += directory.Records.Count;
                foreach (var sub in directory.Subdirectories)
                {
                    folders++;
                    if (!sub.IsLink) next.Add(sub);   // links are other people's folders: not looked into
                }
            }
            level = next;
        }
        return new Totals(folders, items);
    }
}
