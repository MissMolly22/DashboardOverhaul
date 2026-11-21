using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ResoniteModLoader;

namespace ContactsTabOverhaul.Storage;

// One JSON file per account: %AppData%\ContactsTabOverhaul\<user ID>.json. It lives outside the game folder, so it
// survives removing the mod, clearing rml_config, or reinstalling Resonite. (Under Proton on Linux, %AppData% is
// inside Resonite's Proton prefix.) Files from older versions (when the mod was called ContactFolders) are copied
// over the first time an account loads; the old file is left where it was.
// Saves are serialized on the caller's thread (so the snapshot can't change underneath us) and written on a
// background thread, via a temp file and a rename, so a crash mid-write can never leave a half-written file.
public sealed class JsonFolderStore(string directory, params string[] legacyDirectories) : IFolderStore
{
    private const string OldName = "ContactFolders";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly object _writeLock = new();
    // The latest save asked for, per file: an older one still waiting is skipped (per file, so one account's save
    // never skips another's).
    private readonly System.Collections.Generic.Dictionary<string, long> _latest = new();

    public static string DefaultDirectory()
    {
        string appData = AppDataDirectory();
        return Path.Combine(appData.Length > 0 ? appData : RmlConfigDirectory(), "ContactsTabOverhaul");
    }

    // Where older versions kept their files, newest first: %AppData%\ContactFolders (1.1 development builds), then
    // <Resonite>/rml_config/ContactFolders (1.0).
    public static string[] LegacyDirectories()
    {
        string appData = AppDataDirectory();
        return appData.Length > 0
            ? [Path.Combine(appData, OldName), Path.Combine(RmlConfigDirectory(), OldName)]
            : [Path.Combine(RmlConfigDirectory(), OldName)];
    }

    private static string AppDataDirectory() => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    // RML lives in <Resonite>/Libraries; its config folder is beside that.
    private static string RmlConfigDirectory()
    {
        string? libraries = Path.GetDirectoryName(typeof(ResoniteMod).Assembly.Location);
        string root = libraries != null ? Path.GetDirectoryName(libraries) ?? AppContext.BaseDirectory : AppContext.BaseDirectory;
        return Path.Combine(root, "rml_config");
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
            data.BuiltInColors ??= [];
            data.PersonalSpace ??= [];
            data.DefaultNameplates ??= [];
            if (data.Version > FolderData.CurrentVersion) KeepNewerCopy(path, data.Version);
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
                    ResoniteMod.Warn($"Could not save folders to {path}: {ex.Message}");
                }
            }
        });
    }

    // The file was written by a newer version of the mod. This version drops fields it doesn't know on its next save,
    // so keep the file as it was, once per version, in case the newer mod is installed again.
    private static void KeepNewerCopy(string path, int version)
    {
        string copy = path + $".v{version}-backup";
        if (File.Exists(copy)) return;
        try
        {
            File.Copy(path, copy);
            ResoniteMod.Warn($"{path} was saved by a newer ContactsTabOverhaul (data version {version}); a copy was kept as {copy}.");
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn($"Could not back up {path} before loading it with an older ContactsTabOverhaul: {ex.Message}");
        }
    }

    // Copies the newest older-version file for this account, if there is one.
    private void CopyFromLegacy(string ownerId, string path)
    {
        foreach (var legacyDirectory in legacyDirectories)
        {
            string legacy = Path.Combine(legacyDirectory, FileName(ownerId));
            if (!File.Exists(legacy) || Path.GetFullPath(legacy) == Path.GetFullPath(path)) continue;
            try
            {
                Directory.CreateDirectory(directory);
                File.Copy(legacy, path);
                ResoniteMod.Msg($"Moved your saved contact data to {path} (the old copy in {legacyDirectory} was left as a backup).");
            }
            catch (Exception ex)
            {
                ResoniteMod.Warn($"Could not copy {legacy} to {path}: {ex.Message}");
            }
            return;
        }
    }

    private string PathFor(string ownerId) => Path.Combine(directory, FileName(ownerId));

    private static string FileName(string ownerId)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) ownerId = ownerId.Replace(c, '_');
        return ownerId + ".json";
    }
}
