using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ResoniteModLoader;

namespace ContactFolders.Storage;

// One JSON file per account: <Resonite>/rml_config/ContactFolders/<user ID>.json.
// Saves are serialized on the caller's thread (so the snapshot can't change underneath us) and written on a
// background thread, via a temp file and a rename, so a crash mid-write can never leave a half-written file.
public sealed class JsonFolderStore(string directory) : IFolderStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly object _writeLock = new();
    private long _latestSave;

    public static string DefaultDirectory()
    {
        // RML lives in <Resonite>/Libraries; its config folder is beside that.
        string? libraries = Path.GetDirectoryName(typeof(ResoniteMod).Assembly.Location);
        string root = libraries != null ? Path.GetDirectoryName(libraries) ?? AppContext.BaseDirectory : AppContext.BaseDirectory;
        return Path.Combine(root, "rml_config", "ContactFolders");
    }

    public FolderData Load(string ownerId)
    {
        string path = PathFor(ownerId);
        if (!File.Exists(path)) return new FolderData();
        try
        {
            var data = JsonSerializer.Deserialize<FolderData>(File.ReadAllText(path), Options) ?? new FolderData();
            data.Folders ??= [];
            data.Members ??= [];
            data.Pinned ??= [];
            data.LastSeenOnline ??= [];
            data.HeadlessAccounts ??= [];
            data.Version = FolderData.CurrentVersion;
            return data;
        }
        catch (Exception ex)
        {
            // Keep the unreadable file for inspection rather than overwriting it on the next save.
            string aside = path + $".unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Move(path, aside); } catch { /* best effort */ }
            ResoniteMod.Warn($"Could not read {path}; starting with no folders. The old file was kept as {aside}. {ex.Message}");
            return new FolderData();
        }
    }

    public void Save(string ownerId, FolderData data)
    {
        string json = JsonSerializer.Serialize(data, Options);
        string path = PathFor(ownerId);
        long ticket = Interlocked.Increment(ref _latestSave);
        Task.Run(() =>
        {
            lock (_writeLock)
            {
                if (ticket != Interlocked.Read(ref _latestSave)) return;   // a newer save is queued; skip this one
                try
                {
                    Directory.CreateDirectory(directory);
                    string temp = path + ".tmp";
                    File.WriteAllText(temp, json);
                    File.Move(temp, path, overwrite: true);
                }
                catch (Exception ex)
                {
                    ResoniteMod.Warn($"Could not save folders to {path}: {ex.Message}");
                }
            }
        });
    }

    private string PathFor(string ownerId)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) ownerId = ownerId.Replace(c, '_');
        return Path.Combine(directory, ownerId + ".json");
    }
}
