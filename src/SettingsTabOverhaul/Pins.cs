using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FrooxEngine;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// Which settings the Basic Settings page shows: an ordered list of item keys ("MovementSettings.UseSmoothTurn").
// Until the user pins or unpins something it's the built-in list (Layout.Basic); after that it's saved in
// %AppData%\SettingsTabOverhaul\basic.json, outside the Resonite folder so it survives reinstalling the mod.
//
// Read from the Settings feed (a background thread) and changed from pin buttons (the main thread), hence the lock.
internal static class Pins
{
    private const int FileVersion = 1;

    private static readonly object Lock = new();
    private static List<string>? _keys;

    public static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SettingsTabOverhaul", "basic.json");

    public static event Action? Changed;

    public static List<string> Keys()
    {
        lock (Lock) return [.. Loaded()];
    }

    public static bool IsPinned(string key)
    {
        lock (Lock) return Loaded().Contains(key);
    }

    // Pins or unpins one setting; returns whether it's now pinned. A newly pinned setting goes at the end, so its
    // group appears last on the Basic page (or it joins its group if that's already there).
    public static bool Toggle(string key)
    {
        bool pinned;
        lock (Lock)
        {
            var keys = Loaded();
            pinned = !keys.Remove(key);
            if (pinned) keys.Add(key);
            Save(keys);
        }
        Changed?.Invoke();
        return pinned;
    }

    private static List<string> Loaded() => _keys ??= Load();

    private static List<string> Load()
    {
        var path = FilePath;
        if (!File.Exists(path)) return Defaults();
        try
        {
            var data = JsonSerializer.Deserialize<PinFile>(File.ReadAllText(path));
            if (data?.Pinned != null) return data.Pinned;
            throw new InvalidDataException("No pinned list.");
        }
        catch (Exception ex)
        {
            // Keep the unreadable file for inspection and start again from the built-in list.
            var aside = path + ".unreadable";
            try { File.Copy(path, aside, overwrite: true); } catch (Exception) { /* the warning below still says what happened */ }
            ResoniteMod.Warn($"Couldn't read {path} ({ex.Message}); using the default Basic Settings. The old file was copied to {aside}.");
            return Defaults();
        }
    }

    private static void Save(List<string> keys)
    {
        var path = FilePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new PinFile { Version = FileVersion, Pinned = keys },
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            ResoniteMod.Warn($"Couldn't save the Basic Settings list to {path}: {ex.Message}");
        }
    }

    // The built-in Basic page: whole groups for entries with no field names, otherwise the named fields.
    public static List<string> Defaults()
    {
        var keys = new List<string>();
        foreach (var entry in Layout.Basic)
        {
            if (entry.Fields.Length == 0)
                keys.AddRange(SettingsDataFeed.EnumerateSettingProperties(entry.Type, []).Select(i => i.ItemKey));
            else
                keys.AddRange(entry.Fields.Select(f => entry.Type.Name + "." + f));
        }
        return keys;
    }

    private sealed class PinFile
    {
        public int Version { get; set; }
        public List<string>? Pinned { get; set; }
    }
}
