using System;
using System.Collections.Generic;
using System.Linq;
using InventoryTabOverhaul.Storage;

namespace InventoryTabOverhaul;

// Pinned and recently visited folders, sort mode and folder colours for whoever is logged in.
// Loaded lazily per account; every change saves and raises Changed so the panels redraw.
internal static class Places
{
    private static readonly JsonStore Store = new(JsonStore.DefaultDirectory());

    private static string? _userId;
    private static UserData _data = new();

    public static event Action? Changed;

    public static IReadOnlyList<Place> Pinned => _data.Pinned;
    public static IReadOnlyList<Place> Recent => _data.Recent;

    // Switches to `userId`'s data (loading it the first time). Null = logged out: empty lists, nothing saved.
    public static void UseAccount(string? userId)
    {
        if (userId == _userId) return;
        _userId = userId;
        _data = userId != null ? Store.Load(userId) : new UserData();
        Changed?.Invoke();
    }

    public static bool IsPinned(Place place) => _data.Pinned.Exists(p => p.SameAs(place));

    public static void TogglePin(Place place)
    {
        if (_userId == null) return;
        if (_data.Pinned.RemoveAll(p => p.SameAs(place)) == 0) _data.Pinned.Add(place);
        Save();
    }

    public static void Unpin(Place place)
    {
        if (_data.Pinned.RemoveAll(p => p.SameAs(place)) > 0) Save();
    }

    // Records a visit. Walking down a chain of folders keeps one entry that follows you (Avatars, then Avatars\Cute,
    // then Avatars\Cute\Cats is one entry, not three), and stepping back up to a folder you just came through doesn't
    // add it again.
    public static void Visit(Place place)
    {
        if (_userId == null) return;
        var recent = _data.Recent;
        if (recent.Count > 0)
        {
            var newest = recent[0];
            if (newest.SameAs(place) || place.Contains(newest)) return;
            if (newest.Contains(place)) recent.RemoveAt(0);
        }
        recent.RemoveAll(p => p.SameAs(place));
        recent.Insert(0, place);
        int max = Math.Max(1, InventoryTabOverhaul.Config?.GetValue(InventoryTabOverhaul.RecentCount) ?? 8);
        if (recent.Count > max) recent.RemoveRange(max, recent.Count - max);
        Save();
    }

    // Goes up whenever a folder colour changes, so tiles are only recoloured when needed.
    public static int ColorsVersion { get; private set; }

    public static SortMode Sort => Enum.TryParse<SortMode>(_data.Sort, out var mode) ? mode : SortMode.Default;

    public static void SetSort(SortMode mode)
    {
        if (Sort == mode) return;
        _data.Sort = mode.ToString();
        Save();
    }

    // The palette name of a folder's chosen colour, or null for the game's default.
    public static string? FolderColor(Place place) => _data.FolderColors.TryGetValue(place.Key, out var name) ? name : null;

    public static void SetFolderColor(Place place, string? name)
    {
        if (_userId == null || FolderColor(place) == name) return;
        ColorsVersion++;
        if (name == null) _data.FolderColors.Remove(place.Key);
        else _data.FolderColors[place.Key] = name;
        Save();
    }

    // A folder was moved or renamed: pins, recent folders and colours at or under its old path follow it.
    public static void MovePath(string ownerId, string oldPath, string newPath)
    {
        if (_userId == null || oldPath == newPath) return;
        string? Rewrite(string path) =>
            path == oldPath ? newPath : path.StartsWith(oldPath + "\\", StringComparison.Ordinal) ? newPath + path.Substring(oldPath.Length) : null;

        bool changed = false;
        foreach (var place in _data.Pinned.Concat(_data.Recent))
        {
            if (place.OwnerId != ownerId || Rewrite(place.Path) is not { } moved) continue;
            place.Path = moved;
            changed = true;
        }
        if (RekeyFolders(_data.FolderColors, ownerId, Rewrite) > 0)
        {
            ColorsVersion++;
            changed = true;
        }
        if (RekeyFolders(_data.CustomOrder, ownerId, Rewrite) > 0) changed = true;
        if (changed) Save();
    }

    // A folder was deleted: forget pins, recent folders, colours and custom orders at or under its path.
    public static void ForgetPath(string ownerId, string path)
    {
        if (_userId == null) return;
        bool Gone(string ownerOf, string at) =>
            ownerOf == ownerId && (at == path || at.StartsWith(path + "\\", StringComparison.Ordinal));

        int removed = _data.Pinned.RemoveAll(p => Gone(p.OwnerId, p.Path)) + _data.Recent.RemoveAll(p => Gone(p.OwnerId, p.Path));
        int colors = RekeyFolders(_data.FolderColors, ownerId, at => Gone(ownerId, at) ? "" : null);
        if (colors > 0) ColorsVersion++;
        removed += colors + RekeyFolders(_data.CustomOrder, ownerId, at => Gone(ownerId, at) ? "" : null);
        if (removed > 0) Save();
    }

    // Moves (or, when `rewrite` returns "", removes) the "owner|path" keys of `dict` that `rewrite` maps.
    private static int RekeyFolders<T>(Dictionary<string, T> dict, string ownerId, Func<string, string?> rewrite)
    {
        int count = 0;
        foreach (var key in dict.Keys.ToList())
        {
            int bar = key.IndexOf('|');
            if (bar < 0 || key.Substring(0, bar) != ownerId || rewrite(key.Substring(bar + 1)) is not { } moved) continue;
            var value = dict[key];
            dict.Remove(key);
            if (moved.Length > 0) dict[ownerId + "|" + moved] = value;
            count++;
        }
        return count;
    }

    // ---- custom order ----------------------------------------------------------------------------------------------

    public static IReadOnlyList<string>? CustomOrder(string folderKey) =>
        _data.CustomOrder.TryGetValue(folderKey, out var ids) ? ids : null;

    public static void SetCustomOrder(string folderKey, List<string> ids)
    {
        if (_userId == null) return;
        _data.CustomOrder[folderKey] = ids;
        Save();
    }

    public static void ClearRecent()
    {
        if (_data.Recent.Count == 0) return;
        _data.Recent.Clear();
        Save();
    }

    private static void Save()
    {
        if (_userId != null) Store.Save(_userId, _data);
        Changed?.Invoke();
    }
}
