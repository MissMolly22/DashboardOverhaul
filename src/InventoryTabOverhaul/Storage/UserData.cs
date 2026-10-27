using System;
using System.Collections.Generic;

namespace InventoryTabOverhaul.Storage;

// Everything the mod remembers for one account. Saved as JSON by JsonStore.
public sealed class UserData
{
    public const int CurrentVersion = 3;

    public int Version { get; set; } = CurrentVersion;

    // How folder contents are ordered (a SortMode name). v2.
    public string Sort { get; set; } = nameof(SortMode.Default);

    // Folder colours chosen in the details panel: Place.Key → palette colour name. v2.
    public Dictionary<string, string> FolderColors { get; set; } = [];

    // Custom sort order per folder: folder key (Sorter.FolderKey) → tile ids (Sorter.IdOf) in order. v3.
    public Dictionary<string, List<string>> CustomOrder { get; set; } = [];

    // Pinned folders, in the order they're shown.
    public List<Place> Pinned { get; set; } = [];

    // Recently visited folders, newest first.
    public List<Place> Recent { get; set; } = [];
}

public enum SortMode { Default, Alphabetical, FileSize, Types, Custom }

// A folder, found again by walking folder names down from the root of an inventory (yours or a group's). Walking by
// name rather than storing a record ID is what the game itself does (InventoryBrowser._currentPath), and it also
// works for folders reached through a link.
public sealed class Place
{
    // Whose inventory the path starts in: your user ID or a group ID.
    public string OwnerId { get; set; } = "";

    // Folder names below "Inventory", joined with '\'. Never empty: the root itself isn't pinned or remembered.
    public string Path { get; set; } = "";

    public string Name => Path.Substring(Path.LastIndexOf('\\') + 1);

    // A single string for dictionary keys.
    public string Key => OwnerId + "|" + Path;

    public bool SameAs(Place other) =>
        OwnerId == other.OwnerId && string.Equals(Path, other.Path, StringComparison.Ordinal);

    // True if `other` is a folder somewhere inside this one.
    public bool Contains(Place other) =>
        OwnerId == other.OwnerId && other.Path.StartsWith(Path + "\\", StringComparison.Ordinal);
}
