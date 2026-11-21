using System;
using System.Collections.Generic;
using System.Linq;
using ContactsTabOverhaul.Storage;
using SkyFrost.Base;

namespace ContactsTabOverhaul.Model;

// The folder rules for one account, independent of any UI. User changes are saved straight away through the store;
// last-seen times are batched (see MarkSeenOnline / Flush).
internal sealed class FolderBook
{
    // IDs for the built-in folders. User folder IDs are GUIDs, so these can't collide.
    public const string PinnedId = "@pinned";
    public const string HeadlessId = "@headless";
    public const string OfflineId = "@offline";
    public const string InactiveId = "@inactive";

    // Last-seen times only need to be accurate to well under a day, so they're saved at most once an hour per contact.
    private static readonly TimeSpan SeenResolution = TimeSpan.FromHours(1);

    private static readonly Dictionary<string, FolderBook> Books = [];
    private static IFolderStore? _sharedStore;

    private readonly string _ownerId;
    private readonly IFolderStore _store;
    private readonly FolderData _data;
    private bool _dirty;

    private FolderBook(string ownerId, IFolderStore store)
    {
        _ownerId = ownerId;
        _store = store;
        _data = store.Load(ownerId);
        // Drop memberships that point at folders that no longer exist (e.g. a hand-edited file).
        var ids = _data.Folders.Select(f => f.Id).ToHashSet();
        foreach (var contact in _data.Members.Where(m => !ids.Contains(m.Value)).Select(m => m.Key).ToList())
            _data.Members.Remove(contact);
        if (_data.TrackingSince == null)
        {
            _data.TrackingSince = DateTime.UtcNow;
            Save();
        }
    }

    // The book for the logged-in account, loaded on first use and kept for the session. Locked: personal space and
    // nameplate choices look it up from other worlds' threads too.
    public static FolderBook For(string ownerId)
    {
        lock (Books)
        {
            if (!Books.TryGetValue(ownerId, out var book))
            {
                _sharedStore ??= new JsonFolderStore(JsonFolderStore.DefaultDirectory(), JsonFolderStore.LegacyDirectories());
                Books[ownerId] = book = new FolderBook(ownerId, _sharedStore);
            }
            return book;
        }
    }

    public IReadOnlyList<FolderEntry> Folders => _data.Folders;

    public FolderEntry? Get(string folderId) => _data.Folders.FirstOrDefault(f => f.Id == folderId);

    public string? FolderOf(string contactId) => _data.Members.TryGetValue(contactId, out var id) ? id : null;

    public FolderEntry Create(string name)
    {
        var folder = new FolderEntry { Id = Guid.NewGuid().ToString("N"), Name = UniqueName(name) };
        _data.Folders.Add(folder);
        Save();
        return folder;
    }

    public void Rename(string folderId, string name)
    {
        var folder = Get(folderId);
        name = name.Trim();
        if (folder == null || name.Length == 0 || name == folder.Name) return;
        folder.Name = name;
        Save();
    }

    // Moves a folder up (delta -1) or down (delta +1) in the list.
    public void Move(string folderId, int delta)
    {
        int from = _data.Folders.FindIndex(f => f.Id == folderId);
        int to = from + delta;
        if (from < 0 || to < 0 || to >= _data.Folders.Count) return;
        var folder = _data.Folders[from];
        _data.Folders.RemoveAt(from);
        _data.Folders.Insert(to, folder);
        Save();
    }

    // Deletes the folder only; its members go back to the normal list.
    public void Delete(string folderId)
    {
        if (_data.Folders.RemoveAll(f => f.Id == folderId) == 0) return;
        foreach (var contact in _data.Members.Where(m => m.Value == folderId).Select(m => m.Key).ToList())
            _data.Members.Remove(contact);
        Save();
    }

    public bool IsCollapsed(string folderId) => folderId switch
    {
        PinnedId => _data.PinnedCollapsed,
        HeadlessId => _data.HeadlessCollapsed,
        OfflineId => _data.OfflineCollapsed,
        InactiveId => _data.InactiveCollapsed,
        _ => Get(folderId)?.Collapsed ?? false,
    };

    // Works for user folders and the two built-in ones.
    public void SetCollapsed(string folderId, bool collapsed)
    {
        if (IsCollapsed(folderId) == collapsed) return;
        switch (folderId)
        {
            case PinnedId: _data.PinnedCollapsed = collapsed; break;
            case HeadlessId: _data.HeadlessCollapsed = collapsed; break;
            case OfflineId: _data.OfflineCollapsed = collapsed; break;
            case InactiveId: _data.InactiveCollapsed = collapsed; break;
            default:
                var folder = Get(folderId);
                if (folder == null) return;
                folder.Collapsed = collapsed;
                break;
        }
        Save();
    }

    // "Collapse all": every folder shows only its header. Each folder's own collapsed state is kept for when it's off.
    public bool CollapseAll
    {
        get => _data.CollapseAll;
        set
        {
            if (_data.CollapseAll == value) return;
            _data.CollapseAll = value;
            Save();
        }
    }

    public static bool IsBuiltIn(string folderId) => folderId is PinnedId or HeadlessId or OfflineId or InactiveId;

    // The folder's chosen header colour ("#rrggbb"), or null for its default. Works for built-in folders too.
    public string? GetColor(string folderId) =>
        IsBuiltIn(folderId) ? _data.BuiltInColors.GetValueOrDefault(folderId) : Get(folderId)?.Color;

    // null resets to the default colour.
    public void SetColor(string folderId, string? color)
    {
        if (GetColor(folderId) == color) return;
        if (IsBuiltIn(folderId))
        {
            if (color == null) _data.BuiltInColors.Remove(folderId);
            else _data.BuiltInColors[folderId] = color;
        }
        else if (Get(folderId) is { } folder)
        {
            folder.Color = color;
        }
        else return;
        Save();
    }

    // ---- pins -------------------------------------------------------------------------------------------------------

    public IReadOnlyList<string> Pinned => _data.Pinned;

    public bool IsPinned(string contactId) => _data.Pinned.Contains(contactId);

    // Pinning leaves folder membership alone, so an unpinned contact goes back to the folder it was in.
    public void SetPinned(string contactId, bool pinned)
    {
        if (pinned == IsPinned(contactId)) return;
        if (pinned) _data.Pinned.Add(contactId);
        else _data.Pinned.Remove(contactId);
        Save();
    }

    // ---- notes ------------------------------------------------------------------------------------------------------

    public string GetNote(string contactId) => _data.Notes.TryGetValue(contactId, out var note) ? note : "";

    public bool HasNote(string contactId) => _data.Notes.ContainsKey(contactId);

    // An empty (or whitespace-only) note removes the entry.
    public void SetNote(string contactId, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            if (_data.Notes.Remove(contactId)) Save();
            return;
        }
        if (GetNote(contactId) == text) return;
        _data.Notes[contactId] = text;
        Save();
    }

    // ---- per-person view settings ------------------------------------------------------------------------------------

    public bool HasPersonalSpace(string userId) => _data.PersonalSpace.Contains(userId);
    public IReadOnlyList<string> PersonalSpace => _data.PersonalSpace;
    public void SetPersonalSpace(string userId, bool on) => SetIn(_data.PersonalSpace, userId, on);

    public bool UsesDefaultNameplate(string userId) => _data.DefaultNameplates.Contains(userId);
    public void SetDefaultNameplate(string userId, bool on) => SetIn(_data.DefaultNameplates, userId, on);

    private void SetIn(List<string> list, string userId, bool on)
    {
        if (on == list.Contains(userId)) return;
        if (on) list.Add(userId);
        else list.Remove(userId);
        Save();
    }

    // ---- headless accounts ------------------------------------------------------------------------------------------

    public bool IsHeadless(string contactId) => _data.HeadlessAccounts.Contains(contactId);

    // Called with a contact's current session type. Headless marks the account; any real client type (someone
    // logging in with VR/desktop, the chat client, a bot) unmarks it. Unknown (which is what offline contacts
    // report) says nothing either way.
    public void ObserveSessionType(string contactId, UserSessionType type)
    {
        if (type == UserSessionType.Headless && !IsHeadless(contactId))
        {
            _data.HeadlessAccounts.Add(contactId);
            _dirty = true;
        }
        else if (type != UserSessionType.Headless && type != UserSessionType.Unknown && _data.HeadlessAccounts.Remove(contactId))
        {
            _dirty = true;
        }
    }

    // ---- last seen online -------------------------------------------------------------------------------------------

    // Contacts seen online during this session, so the moment they go offline can be recorded too.
    private readonly HashSet<string> _onlineNow = [];

    // Called for every contact on each layout pass with its current status. Records the time while the contact is
    // online and once more when they go offline. Batched: call Flush() after the pass.
    public void ObserveStatus(string contactId, bool online, DateTime now)
    {
        if (online)
        {
            _onlineNow.Add(contactId);
            MarkSeenOnline(contactId, now);
        }
        else if (_onlineNow.Remove(contactId))
        {
            MarkSeenOnline(contactId, now);
        }
    }

    private void MarkSeenOnline(string contactId, DateTime now)
    {
        if (_data.LastSeenOnline.TryGetValue(contactId, out var last) && now - last < SeenResolution) return;
        _data.LastSeenOnline[contactId] = now;
        _dirty = true;
    }

    public void Flush()
    {
        if (_dirty) Save();
    }

    // When the contact was last seen online, or, if never, when tracking began.
    // The latest evidence that a contact was active: the mod seeing them online, or the latest message between you
    // (the cloud keeps that per contact, so it covers time before the mod was installed). Null if there's neither.
    public DateTime? LastActivity(string contactId, DateTime latestMessageUtc)
    {
        DateTime? seen = _data.LastSeenOnline.TryGetValue(contactId, out var last) ? last : null;
        DateTime? message = latestMessageUtc > DateTime.MinValue ? latestMessageUtc : null;
        return seen > message || message == null ? seen : message;
    }

    // Inactive = no evidence of activity within `threshold`. A contact with no evidence at all counts as inactive;
    // they leave the folder the moment they're seen online.
    public bool IsInactive(string contactId, DateTime latestMessageUtc, DateTime now, TimeSpan threshold) =>
        LastActivity(contactId, latestMessageUtc) is not { } last || now - last >= threshold;

    // Puts a contact in a folder (moving it out of any other), or back in the normal list when folderId is null.
    public void Assign(string contactId, string? folderId)
    {
        if (folderId == null)
        {
            if (_data.Members.Remove(contactId)) Save();
            return;
        }
        if (Get(folderId) == null || FolderOf(contactId) == folderId) return;
        _data.Members[contactId] = folderId;
        Save();
    }

    private string UniqueName(string name)
    {
        string candidate = name;
        for (int n = 2; _data.Folders.Any(f => f.Name == candidate); n++) candidate = $"{name} {n}";
        return candidate;
    }

    private void Save()
    {
        _dirty = false;
        _store.Save(_ownerId, _data);
    }
}
