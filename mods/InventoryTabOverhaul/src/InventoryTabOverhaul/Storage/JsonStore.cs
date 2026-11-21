using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ResoniteModLoader;

namespace InventoryTabOverhaul.Storage;

// One JSON file per account: %AppData%\InventoryTabOverhaul\<user ID>.json. It lives outside the game folder, so it
// survives removing the mod, clearing rml_config, or reinstalling Resonite (same place as ContactsTabOverhaul and
// WorldsTabOverhaul keep theirs). Saves are serialized on the caller's thread and written on a background thread via
// a temp file and a rename, so a crash mid-write can never leave a half-written file.
internal sealed class JsonStore(string directory)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly object _writeLock = new();
    // The latest save asked for, per file: an older one still waiting is skipped (per file, so one account's save
    // never skips another's).
    private readonly System.Collections.Generic.Dictionary<string, long> _latest = new();

    public static string DefaultDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (appData.Length == 0) appData = AppContext.BaseDirectory;
        return Path.Combine(appData, "InventoryTabOverhaul");
    }

    public UserData Load(string userId)
    {
        string path = PathFor(userId);
        if (!File.Exists(path)) return new UserData();
        try
        {
            var data = JsonSerializer.Deserialize<UserData>(File.ReadAllText(path), Options) ?? new UserData();
            data.Pinned ??= [];
            data.Recent ??= [];
            data.FolderColors ??= [];
            data.CustomOrder ??= [];
            if (!System.Enum.TryParse<SortMode>(data.Sort, out _)) data.Sort = nameof(SortMode.Default);
            data.Pinned.RemoveAll(p => p == null || string.IsNullOrEmpty(p.Path) || string.IsNullOrEmpty(p.OwnerId));
            data.Recent.RemoveAll(p => p == null || string.IsNullOrEmpty(p.Path) || string.IsNullOrEmpty(p.OwnerId));
            data.Version = UserData.CurrentVersion;
            return data;
        }
        catch (Exception ex)
        {
            // Keep the unreadable file for inspection rather than overwriting it on the next save.
            string aside = path + $".unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Move(path, aside); } catch { /* best effort */ }
            ResoniteMod.Warn($"Could not read {path}; starting fresh. The old file was kept as {aside}. {ex.Message}");
            return new UserData();
        }
    }

    public void Save(string userId, UserData data)
    {
        string json = JsonSerializer.Serialize(data, Options);
        string path = PathFor(userId);
        long ticket;
        lock (_latest) _latest[path] = ticket = _latest.GetValueOrDefault(path) + 1;
        Task.Run(() =>
        {
            lock (_writeLock)
            {
                lock (_latest) if (_latest[path] != ticket) return;   // a newer save of this file is queued; skip this one
                try
                {
                    Directory.CreateDirectory(directory);
                    string temp = path + ".tmp";
                    File.WriteAllText(temp, json);
                    File.Move(temp, path, overwrite: true);
                }
                catch (Exception ex)
                {
                    ResoniteMod.Warn($"Could not save to {path}: {ex.Message}");
                }
            }
        });
    }

    private string PathFor(string userId)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) userId = userId.Replace(c, '_');
        return Path.Combine(directory, userId + ".json");
    }
}
