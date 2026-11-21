using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FrooxEngine;
using ResoniteModLoader;
using Record = FrooxEngine.Store.Record;

namespace WorldsTabOverhaul;

// The favourite worlds of whoever is logged in. Only the record IDs (and the name, to make the file readable) are
// saved; the records themselves are fetched once per session (local cache first) so the list can show thumbnails.
// Everything here runs on the userspace world's thread.
internal static class Favorites
{
    public sealed class Entry
    {
        public string OwnerId { get; set; } = "";
        public string RecordId { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime Added { get; set; }
    }

    public sealed class Data
    {
        public const int CurrentVersion = 1;
        public int Version { get; set; } = CurrentVersion;
        public List<Entry> Worlds { get; set; } = [];
    }

    private static string? _userId;
    private static Data _data = new();
    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Record> Records = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Fetching = new(StringComparer.OrdinalIgnoreCase);

    // Bumped on every change, so the Favorite Worlds list can tell whether what it shows is out of date.
    public static int Stamp { get; private set; }

    public static event Action? Changed;

    private static string Key(string ownerId, string recordId) => ownerId + "/" + recordId;

    public static void EnsureLoaded(Engine engine)
    {
        string? userId = engine.Cloud.CurrentUserID;
        if (userId == _userId) return;
        _userId = userId;
        Entries.Clear();
        Records.Clear();
        _data = userId != null ? Store.Load(userId) : new Data();
        foreach (var entry in _data.Worlds) Entries[Key(entry.OwnerId, entry.RecordId)] = entry;
        Stamp++;
        FetchMissing(engine);
        Changed?.Invoke();
    }

    // Favourites belong to an account; there's nothing to show or change while logged out.
    public static bool Available(Engine engine)
    {
        EnsureLoaded(engine);
        return _userId != null;
    }

    public static bool Contains(Engine engine, Record record)
    {
        EnsureLoaded(engine);
        return Entries.ContainsKey(Key(record.OwnerId, record.RecordId));
    }

    // Returns whether the world is a favourite afterwards.
    public static bool Toggle(Engine engine, Record record)
    {
        EnsureLoaded(engine);
        if (_userId == null)
        {
            ResoniteMod.Warn("Log in to favourite worlds; favourites are saved per account.");
            return false;
        }
        if (string.IsNullOrEmpty(record.OwnerId) || string.IsNullOrEmpty(record.RecordId)) return Contains(engine, record);
        string key = Key(record.OwnerId, record.RecordId);
        bool added;
        if (Entries.Remove(key))
        {
            _data.Worlds.RemoveAll(e => string.Equals(Key(e.OwnerId, e.RecordId), key, StringComparison.OrdinalIgnoreCase));
            Records.Remove(key);
            added = false;
        }
        else
        {
            var entry = new Entry { OwnerId = record.OwnerId, RecordId = record.RecordId, Name = record.Name ?? "", Added = DateTime.UtcNow };
            _data.Worlds.Add(entry);
            Entries[key] = entry;
            Records[key] = record;
            added = true;
        }
        Stamp++;
        Store.Save(_userId, _data);
        Changed?.Invoke();
        return added;
    }

    // The favourites whose records have loaded, newest favourite first.
    public static List<Record> Snapshot()
    {
        var list = new List<Record>(_data.Worlds.Count);
        for (int i = _data.Worlds.Count - 1; i >= 0; i--)
            if (Records.TryGetValue(Key(_data.Worlds[i].OwnerId, _data.Worlds[i].RecordId), out var record))
                list.Add(record);
        return list;
    }

    private static void FetchMissing(Engine engine)
    {
        string? userId = _userId;
        foreach (var entry in _data.Worlds)
        {
            string key = Key(entry.OwnerId, entry.RecordId);
            if (Records.ContainsKey(key) || !Fetching.Add(key)) continue;
            engine.RecordManager.FetchRecord(entry.OwnerId, entry.RecordId, TimeSpan.FromHours(12)).ContinueWith(task =>
            {
                Userspace.UserspaceWorld?.RunSynchronously(() => Guard.Try("loading a favourite world", () =>
                {
                    Fetching.Remove(key);
                    if (userId != _userId || !Entries.ContainsKey(key)) return;
                    var result = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                    if (result?.IsOK == true && result.Entity != null)
                    {
                        Records[key] = result.Entity;
                        Stamp++;
                        Changed?.Invoke();
                    }
                    else
                    {
                        ResoniteMod.Warn($"Could not load favourite world {entry.Name} ({key}): " +
                                         (task.Exception?.InnerException?.Message ?? result?.State.ToString() ?? "no result"));
                    }
                }));
            });
        }
    }

    // One JSON file per account in %AppData%\WorldsTabOverhaul, outside the game folder, so favourites survive
    // reinstalling Resonite or the mod. Written on a background thread via a temp file and a rename.
    private static class Store
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
        private static readonly object WriteLock = new();
        // The latest save asked for, per file: an older one still waiting is skipped (per file, so one account's save
        // never skips another's).
        private static readonly System.Collections.Generic.Dictionary<string, long> Latest = new();

        private static string Directory()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData.Length > 0 ? appData : AppContext.BaseDirectory, "WorldsTabOverhaul");
        }

        private static string PathFor(string userId)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) userId = userId.Replace(c, '_');
            return Path.Combine(Directory(), userId + ".json");
        }

        public static Data Load(string userId)
        {
            string path = PathFor(userId);
            if (!File.Exists(path)) return new Data();
            try
            {
                var data = JsonSerializer.Deserialize<Data>(File.ReadAllText(path), Options) ?? new Data();
                data.Worlds ??= [];
                data.Worlds.RemoveAll(e => string.IsNullOrEmpty(e.OwnerId) || string.IsNullOrEmpty(e.RecordId));
                return data;
            }
            catch (Exception ex)
            {
                // Keep the unreadable file for inspection rather than overwriting it on the next save.
                string aside = path + $".unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
                try { File.Move(path, aside); } catch { /* best effort */ }
                ResoniteMod.Warn($"Could not read {path}; starting with no favourite worlds. The old file was kept as {aside}. {ex.Message}");
                return new Data();
            }
        }

        public static void Save(string userId, Data data)
        {
            string json = JsonSerializer.Serialize(data, Options);
            string path = PathFor(userId);
            long ticket;
        lock (Latest) Latest[path] = ticket = Latest.GetValueOrDefault(path) + 1;
            Task.Run(() =>
            {
                lock (WriteLock)
                {
                    lock (Latest) if (Latest[path] != ticket) return;   // a newer save of this file is queued; skip this one
                    try
                    {
                        System.IO.Directory.CreateDirectory(Directory());
                        string temp = path + ".tmp";
                        File.WriteAllText(temp, json);
                        File.Move(temp, path, overwrite: true);
                    }
                    catch (Exception ex)
                    {
                        ResoniteMod.Warn($"Could not save favourite worlds to {path}: {ex.Message}");
                    }
                }
            });
        }
    }
}
