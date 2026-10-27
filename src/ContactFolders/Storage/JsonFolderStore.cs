using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ResoniteModLoader;

namespace ContactFolders.Storage;

// One JSON file per account: %AppData%\ContactFolders\<user ID>.json. It lives outside the game folder, so it
// survives removing the mod, clearing rml_config, or reinstalling Resonite. (Under Proton on Linux, %AppData% is
// inside Resonite's Proton prefix.) Files from older versions in <Resonite>/rml_config/ContactFolders are copied
// over the first time an account loads; the old file is left where it was.
// Saves are serialized on the caller's thread (so the snapshot can't change underneath us) and written on a
// background thread, via a temp file and a rename, so a crash mid-write can never leave a half-written file.
public sealed class JsonFolderStore(string directory, string? legacyDirectory = null) : IFolderStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly object _writeLock = new();
    private long _latestSave;

    public static string DefaultDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return string.IsNullOrEmpty(appData) ? LegacyDirectory() : Path.Combine(appData, "ContactFolders");
    }

    // Where versions up to 1.0 kept their files: <Resonite>/rml_config/ContactFolders. RML lives in
    // <Resonite>/Libraries, so its config folder is beside that.
    public static string LegacyDirectory()
    {
        string? libraries = Path.GetDirectoryName(typeof(ResoniteMod).Assembly.Location);
        string root = libraries != null ? Path.GetDirectoryName(libraries) ?? AppContext.BaseDirectory : AppContext.BaseDirectory;
        return Path.Combine(root, "rml_config", "ContactFolders");
    }

    public FolderData Load(string ownerId)
    {
        string path = PathFor(ownerId);
        if (!File.Exists(path)) CopyFromLegacy(ownerId, path);
        if (!File.Exists(path)) return new FolderData();
        try
        {
            var data = JsonSerializer.Deserialize<FolderData>(File.ReadAllText(path), Options) ?? new FolderData();
            data.Folders ??= [];
            data.Members ??= [];
            data.Pinned ??= [];
            data.LastSeenOnline ??= [];
            data.HeadlessAccounts ??= [];
            data.Notes ??= [];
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

    private void CopyFromLegacy(string ownerId, string path)
    {
        if (legacyDirectory == null) return;
        string legacy = Path.Combine(legacyDirectory, FileName(ownerId));
        if (!File.Exists(legacy) || Path.GetFullPath(legacy) == Path.GetFullPath(path)) return;
        try
        {
            Directory.CreateDirectory(directory);
            File.Copy(legacy, path);
            ResoniteMod.Msg($"Moved your ContactFolders data to {path} (the old copy in {legacyDirectory} was left as a backup).");
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn($"Could not copy {legacy} to {path}: {ex.Message}");
        }
    }

    private string PathFor(string ownerId) => Path.Combine(directory, FileName(ownerId));

    private static string FileName(string ownerId)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) ownerId = ownerId.Replace(c, '_');
        return ownerId + ".json";
    }
}
