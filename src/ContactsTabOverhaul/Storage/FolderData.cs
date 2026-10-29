using System;
using System.Collections.Generic;

namespace ContactsTabOverhaul.Storage;

// Everything the mod remembers for one Resonite account. Contacts are always keyed by user ID ("U-..."), never by
// username, since usernames can change. Plain data only, so any store (local file now, cloud later) can carry it.
// Fields added in later versions get defaults, so older files load unchanged.
public sealed class FolderData
{
    // The data format version, raised whenever a field is added (the "vN:" notes below). New fields need no
    // migration, so loading never reads it; it's written so that an older mod loading a newer file can tell, and keep
    // a copy before its save drops the fields it doesn't know (JsonFolderStore.KeepNewerCopy).
    public const int CurrentVersion = 8;

    public int Version { get; set; } = CurrentVersion;

    // In display order, top to bottom.
    public List<FolderEntry> Folders { get; set; } = [];

    // Contact user ID -> folder ID. A contact is in at most one folder.
    public Dictionary<string, string> Members { get; set; } = [];

    // v2: pinned contact user IDs, in the order they were pinned. A pinned contact shows only in Pinned, and goes
    // back to its folder (if any) when unpinned.
    public List<string> Pinned { get; set; } = [];

    // v2: collapse state of the two built-in folders.
    public bool PinnedCollapsed { get; set; }
    public bool InactiveCollapsed { get; set; } = true;

    // v2: when the mod last saw each contact online (UTC). Resonite doesn't tell clients when an offline contact was
    // last online, so the mod records it itself while it runs.
    public Dictionary<string, DateTime> LastSeenOnline { get; set; } = [];

    // v2: when the mod started recording LastSeenOnline (UTC). For reference only.
    public DateTime? TrackingSince { get; set; }

    // v3: contacts seen online running only a headless session. Remembered, because once offline nothing tells
    // a client what kind of account it was.
    public List<string> HeadlessAccounts { get; set; } = [];
    public bool HeadlessCollapsed { get; set; }

    // v6: collapse state of the built-in Offline folder (collapsed until you open it).
    public bool OfflineCollapsed { get; set; } = true;

    // v7: the toolbar's "collapse all" mode: every folder shows only its header, online people included.
    public bool CollapseAll { get; set; }

    // v8: people given personal space (hidden when they come close), and people whose custom nameplate is replaced
    // by the regular one for you.
    public List<string> PersonalSpace { get; set; } = [];
    public List<string> DefaultNameplates { get; set; } = [];

    // v4: your private notes about contacts (contact user ID -> text).
    public Dictionary<string, string> Notes { get; set; } = [];

    // v5: header colours chosen for the built-in folders (folder ID -> "#rrggbb"); missing = the default colour.
    public Dictionary<string, string> BuiltInColors { get; set; } = [];
}

public sealed class FolderEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Collapsed { get; set; }

    // v5: header colour as "#rrggbb", or null for the default.
    public string? Color { get; set; }
}
