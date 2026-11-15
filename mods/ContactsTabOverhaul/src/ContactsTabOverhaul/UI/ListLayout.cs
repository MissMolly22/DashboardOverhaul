using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using ContactsTabOverhaul.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;
using SkyFrost.Base;

namespace ContactsTabOverhaul;

// Owns our rows inside the Contacts list and decides the order and visibility of every row.
//
// How the list works: every contact row is a child slot of `ContactsDialog._listRoot`, which has a VerticalLayout.
// The layout places children in the order of their Slot.OrderOffset, so "sorting" just means rewriting those numbers,
// and hiding a row means Slot.ActiveSelf = false (an inactive child takes no space in the layout). Our own rows
// (toolbar, folder headers, folder editors, the "Contacts" divider) are extra children of that same slot.
//
// Top to bottom: toolbar, Pinned, your folders, Headlesses, "Contacts" divider, the rest (online people and
// requests), Offline, Inactive.
//
// Our rows are only ever created or destroyed inside Sort, which runs from OnCommonUpdate. Button handlers just change
// the model and set `sortList`, so a button is never destroyed while its own press is being handled.
internal static partial class ListLayout
{
    private const string NewFolderName = "New folder";

    private sealed class FolderRow(string folderId, Slot header, Image background, Button toggle, bool builtIn)
    {
        public readonly string FolderId = folderId;
        public readonly Slot Header = header;
        public readonly Image Background = background;
        public readonly Button Toggle = toggle;
        // Built-in folders (Pinned, Headlesses, Inactive) can only be recoloured, and hide their header when empty.
        public readonly bool BuiltIn = builtIn;
        public bool Collapsed;
        public bool FullyCollapsed;   // "collapse all" is on and this folder wasn't opened: shows its header only
        public int MemberCount;
        public colorX? Color;   // the colour last applied to the header
        // While editing: the rename/move/delete row (your folders only) and the colour row (all folders).
        public Slot? Editor;
        public Button? Delete;
        public bool DeleteArmed;
        public Slot? Colors;
        public readonly List<(Button Swatch, string Hex)> Swatches = [];
    }

    private sealed class State
    {
        public string? OwnerId;
        public Slot? Toolbar;
        public Slot? Divider;
        public bool DividerWanted;
        public readonly Dictionary<string, FolderRow> Folders = [];
        public string? EditingFolderId;
        // Every real contact row, with the folder it was placed in (null = the normal list). Rebuilt by each Sort.
        public readonly Dictionary<ContactItem, FolderRow?> Placement = [];
        // Our own row slots, rebuilt whenever rows are added or removed, so telling them apart is one lookup.
        public readonly HashSet<Slot> OurRows = [];
        // Each list child's ContactItem (or null for other slots), looked up once.
        public readonly Dictionary<Slot, ContactItem?> ItemOf = [];
        // Each contact's searchable names, with how many alternate names they were built from.
        public readonly Dictionary<ContactItem, (int Count, string[] Names)> SearchNames = [];
        public readonly ToolbarState Bar = new();
        // Folders opened by clicking their header while "collapse all" is on (cleared when the mode changes).
        public readonly HashSet<string> Peeked = [];
        public bool TornDown;
    }

    // One State per dialog, without keeping a disposed dialog alive (the table holds its keys weakly).
    private static readonly ConditionalWeakTable<ContactsDialog, State> States = new();

    public static void Attach(ContactsDialog dialog)
    {
        States.GetValue(dialog, _ => new State());
        dialog.sortList = true;
    }

    public static void Sort(ContactsDialog dialog)
    {
        if (ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.SimulateFailure) == true)
            throw new InvalidOperationException("Simulated failure (the simulate_failure debug setting is on).");

        var timer = Stopwatch.StartNew();
        var state = States.GetValue(dialog, _ => new State());
        string? owner = dialog.Cloud.CurrentUserID;
        if (owner != state.OwnerId)
        {
            // Logged out, or a different account: its folders are different, so start the rows over.
            DestroyRows(state);
            state.OwnerId = owner;
        }
        var book = owner != null ? FolderBook.For(owner) : null;
        var listRoot = dialog._listRoot.Target;
        SyncRows(dialog, state, book, listRoot);

        var now = DateTime.UtcNow;
        int inactiveDays = ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.InactiveDays) ?? 30;
        var inactiveAfter = TimeSpan.FromDays(inactiveDays);

        // Sort every child into its section.
        var members = state.Folders.Keys.ToDictionary(id => id, _ => new List<ContactItem>());
        var normal = new List<ContactItem>();
        var others = new List<Slot>();
        state.Placement.Clear();
        foreach (var child in listRoot.Children)
        {
            if (state.OurRows.Contains(child)) continue;
            // GetComponent searches the slot's component list; a row's ContactItem never changes, so look it up once.
            if (!state.ItemOf.TryGetValue(child, out var item)) state.ItemOf[child] = item = child.GetComponent<ContactItem>();
            if (item?.Contact == null)
            {
                others.Add(child);
                continue;
            }
            // Search results from the cloud are temporary rows for people who aren't contacts; they stay in the
            // normal list and the engine controls their visibility.
            string id = item.Contact.ContactUserId;
            bool isContact = dialog._contactItems.ContainsKey(id);
            bool online = IsOnline(item);
            if (isContact && book != null)
            {
                book.ObserveStatus(id, online, now);
                if (item.Data?.CurrentStatus is { } status) book.ObserveSessionType(id, status.SessionType);
            }

            // Your choices first (pinned, your folders), then the automatic folders.
            string? folderId = null;
            if (isContact && book != null)
            {
                if (book.IsPinned(id)) folderId = FolderBook.PinnedId;
                else if (book.FolderOf(id) is { } userFolder) folderId = userFolder;
                else if (book.IsHeadless(id)) folderId = FolderBook.HeadlessId;
                else if (!online && IsMutualContact(dialog, item.Contact))
                    folderId = inactiveDays > 0 && book.IsInactive(id, ToUtc(item.Contact.LatestMessageTime), now, inactiveAfter)
                        ? FolderBook.InactiveId
                        : FolderBook.OfflineId;
            }
            if (folderId != null && members.TryGetValue(folderId, out var list))
            {
                list.Add(item);
                state.Placement[item] = state.Folders[folderId];
            }
            else
            {
                normal.Add(item);
                if (isContact) state.Placement[item] = null;
            }
        }
        book?.Flush();
        if (state.ItemOf.Count > listRoot.ChildrenCount + 64)
        {
            foreach (var gone in state.ItemOf.Keys.Where(s => s.IsRemoved).ToList()) state.ItemOf.Remove(gone);
            foreach (var gone in state.SearchNames.Keys.Where(i => i.IsRemoved).ToList()) state.SearchNames.Remove(gone);
        }

        // Every OrderOffset write fires change events and makes the layout re-order all children, even when the value
        // is the same (Resonite's sync fields don't compare). The engine's own sort rewrites every row each time;
        // we only write rows whose position actually changed.
        long order = 0;
        int moved = 0;
        void Place(Slot slot)
        {
            long offset = order++ * 100;
            if (slot.OrderOffset == offset) return;
            slot.OrderOffset = offset;
            moved++;
        }
        void PlaceFolder(string folderId, string name)
        {
            var row = state.Folders[folderId];
            var list = members[folderId];
            list.Sort(CompareInFolder);
            row.Collapsed = book!.IsCollapsed(folderId);
            // In "collapse all" mode a folder is folded to its header unless it was opened by clicking it, and an
            // opened one shows everyone (it's open, not just "collapsed but showing online people").
            bool collapseAll = book.CollapseAll;
            bool peeked = state.Peeked.Contains(folderId);
            row.FullyCollapsed = collapseAll && !peeked;
            if (collapseAll) row.Collapsed = !peeked;
            row.MemberCount = list.Count;
            SetText(row.Toggle.Label, folderId is FolderBook.InactiveId or FolderBook.OfflineId   // all offline anyway
                ? $"{Arrow(row.Collapsed)}  {name}   ({list.Count})"
                : $"{Arrow(row.Collapsed)}  {name}   ({list.Count(IsOnline)}/{list.Count} online)");
            ApplyColor(book, row);
            Place(row.Header);
            if (row.Editor != null) Place(row.Editor);
            if (row.Colors != null) Place(row.Colors);
            foreach (var item in list) Place(item.Slot);
        }

        if (state.Toolbar != null) Place(state.Toolbar);
        if (book != null)
        {
            PlaceFolder(FolderBook.PinnedId, "Pinned");
            foreach (var folder in book.Folders) PlaceFolder(folder.Id, folder.Name);
            PlaceFolder(FolderBook.HeadlessId, "Headlesses");
        }
        state.DividerWanted = book != null && (book.Folders.Count > 0 || members[FolderBook.PinnedId].Count > 0 ||
                                               members[FolderBook.HeadlessId].Count > 0);
        if (state.Divider != null) Place(state.Divider);
        normal.Sort(CompareLikeEngine);
        foreach (var item in normal) Place(item.Slot);
        if (book != null)
        {
            PlaceFolder(FolderBook.OfflineId, "Offline");
            PlaceFolder(FolderBook.InactiveId, $"Inactive {inactiveDays}+ days");
        }
        foreach (var slot in others) Place(slot);

        int shown = ApplyVisibility(dialog, state);
        if (ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.LogTimings) == true)
            ResoniteMod.Msg($"Sorted {state.Placement.Count} contacts in {timer.Elapsed.TotalMilliseconds:F2} ms " +
                            $"({moved} rows moved, {shown} shown/hidden)");
    }

    // The search filter, run on every keystroke in place of the engine's (see DialogPatches.BeforeSearchTextChanged).
    // Returns false if the list isn't ours to filter (not attached yet, or torn down).
    public static bool Filter(ContactsDialog dialog)
    {
        if (!States.TryGetValue(dialog, out var state) || state.TornDown) return false;
        var timer = Stopwatch.StartNew();
        int changed = ApplyVisibility(dialog, state);
        if (ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.LogTimings) == true)
            ResoniteMod.Msg($"Filtered \"{SearchTerm(dialog)}\" over {state.Placement.Count} contacts in " +
                            $"{timer.Elapsed.TotalMilliseconds:F2} ms ({changed} shown/hidden)");
        return true;
    }

    // Shows or hides rows for the current search text, collapse state and unread view. Returns how many rows changed.
    private static int ApplyVisibility(ContactsDialog dialog, State state)
    {
        string term = SearchTerm(dialog);
        bool searching = term.Length > 0;
        bool anyUnread = false;
        foreach (var item in state.Placement.Keys)
            if (!item.IsRemoved && item.HasMessages) { anyUnread = true; break; }
        UpdateToolbar(dialog, state, anyUnread);
        bool unreadOnly = state.Bar.UnreadOnly;

        int changed = 0;
        var shownInFolder = new Dictionary<FolderRow, int>();
        foreach (var (item, folder) in state.Placement)
        {
            if (item.IsRemoved) continue;
            // The unread view shows only contacts with unread messages (a contact drops out once read). Otherwise,
            // while searching, every match shows, even inside a collapsed folder. Otherwise a collapsed folder hides
            // its offline members (all its members in "collapse all" mode), and never anyone with unread messages:
            // they stay in view until read, and the engine's unread-count change then triggers a re-sort.
            bool visible = unreadOnly ? item.HasMessages && (!searching || Matches(state, item, term))
                : searching ? Matches(state, item, term)
                : item.HasMessages || folder == null || !folder.Collapsed || (!folder.FullyCollapsed && IsOnline(item));
            if (SetActive(item.Slot, visible)) changed++;
            if (visible && folder != null) shownInFolder[folder] = shownInFolder.GetValueOrDefault(folder) + 1;
        }
        bool plainList = !searching && !unreadOnly;
        foreach (var row in state.Folders.Values)
        {
            bool header = unreadOnly ? false : searching ? shownInFolder.ContainsKey(row) : !row.BuiltIn || row.MemberCount > 0;
            SetActive(row.Header, header);
            if (row.Editor != null) SetActive(row.Editor, plainList);
            if (row.Colors != null) SetActive(row.Colors, plainList);
        }
        if (state.Divider != null) SetActive(state.Divider, plainList && state.DividerWanted);
        return changed;
    }

    // Removes our rows and hands the list back to the engine. Safe to call repeatedly.
    public static void Teardown(ContactsDialog dialog)
    {
        if (!States.TryGetValue(dialog, out var state) || state.TornDown) return;
        state.TornDown = true;
        try
        {
            RestoreSearch(dialog, state);
            DestroyRows(state);
            // Undo our hiding, using the engine's own search rule.
            string term = SearchTerm(dialog);
            foreach (var item in dialog._contactItems.Values)
                if (!item.IsRemoved) SetActive(item.Slot, term.Length == 0 || Matches(state, item, term));
        }
        finally
        {
            dialog.sortList = true;
        }
    }

    // ---- our rows ---------------------------------------------------------------------------------------------------

    private static void SyncRows(ContactsDialog dialog, State state, FolderBook? book, Slot listRoot)
    {
        if (book == null)
        {
            // Logged out: no toolbar, so the search box must be reachable again.
            RestoreSearch(dialog, state);
            DestroyRows(state);
            return;
        }

        state.Toolbar ??= BuildToolbar(dialog, state, book, listRoot);
        foreach (var builtIn in new[] { FolderBook.PinnedId, FolderBook.HeadlessId, FolderBook.OfflineId, FolderBook.InactiveId })
            if (!state.Folders.ContainsKey(builtIn))
                state.Folders[builtIn] = BuildFolderRow(dialog, state, book, listRoot, builtIn, builtIn: true);

        foreach (var id in state.Folders.Where(f => !f.Value.BuiltIn && book.Get(f.Key) == null).Select(f => f.Key).ToList())
        {
            DestroyFolderRow(state.Folders[id]);
            state.Folders.Remove(id);
        }
        if (state.EditingFolderId != null && !state.Folders.ContainsKey(state.EditingFolderId)) state.EditingFolderId = null;
        foreach (var folder in book.Folders)
            if (!state.Folders.ContainsKey(folder.Id))
                state.Folders[folder.Id] = BuildFolderRow(dialog, state, book, listRoot, folder.Id, builtIn: false);

        // The editing rows exist only for the folder being edited.
        foreach (var row in state.Folders.Values)
        {
            bool editing = state.EditingFolderId == row.FolderId;
            if (editing)
            {
                if (!row.BuiltIn && row.Editor == null) BuildEditor(dialog, state, book, listRoot, row, book.Get(row.FolderId)!.Name);
                if (row.Colors == null) BuildColors(dialog, book, listRoot, row);
                continue;
            }
            if (row.Editor != null)
            {
                row.Editor.Destroy();
                row.Editor = null;
                row.Delete = null;
                row.DeleteArmed = false;
            }
            if (row.Colors != null)
            {
                row.Colors.Destroy();
                row.Colors = null;
                row.Swatches.Clear();
            }
        }

        state.Divider ??= BuildDivider(listRoot);
        RememberOurRows(state);
    }

    private static void RememberOurRows(State state)
    {
        state.OurRows.Clear();
        if (state.Toolbar != null) state.OurRows.Add(state.Toolbar);
        if (state.Divider != null) state.OurRows.Add(state.Divider);
        foreach (var row in state.Folders.Values)
        {
            state.OurRows.Add(row.Header);
            if (row.Editor != null) state.OurRows.Add(row.Editor);
            if (row.Colors != null) state.OurRows.Add(row.Colors);
        }
    }

    private static FolderRow BuildFolderRow(ContactsDialog dialog, State state, FolderBook book, Slot listRoot, string folderId, bool builtIn)
    {
        var color = FolderColors.For(book, folderId);
        var ui = Rows.Begin(listRoot, "ContactsTabOverhaul Folder", color, out var header);
        var toggle = Rows.WideButton(ui, "", color, () =>
        {
            // In "collapse all" mode, clicking opens or closes just this folder for now; otherwise it's the folder's
            // own remembered collapsed state.
            if (book.CollapseAll)
            {
                if (!state.Peeked.Remove(folderId)) state.Peeked.Add(folderId);
            }
            else book.SetCollapsed(folderId, !book.IsCollapsed(folderId));
            dialog.sortList = true;
        });
        Rows.SmallButton(ui, "Edit", 56f, () =>
        {
            state.EditingFolderId = state.EditingFolderId == folderId ? null : folderId;
            dialog.sortList = true;
        });
        return new FolderRow(folderId, header, header.GetComponent<Image>(), toggle, builtIn) { Color = color };
    }

    // Recolours a header (its panel and its button) when the folder's colour has changed, and moves the ✓ to the
    // chosen swatch. A button's colour is driven by its ColorDrivers, so it's changed with SetColors, not the tint.
    private static void ApplyColor(FolderBook book, FolderRow row)
    {
        var color = FolderColors.For(book, row.FolderId);
        if (row.Color != color)
        {
            row.Background.Tint.Value = color;
            row.Toggle.SetColors(color);
            row.Color = color;
        }
        string? chosen = book.GetColor(row.FolderId);
        foreach (var (swatch, hex) in row.Swatches)
            if (!swatch.IsRemoved) SetText(swatch.Label, hex == chosen ? "✓" : "");
    }

    // The colour row under a folder being edited: one swatch per palette colour, and Reset (back to the default).
    private static void BuildColors(ContactsDialog dialog, FolderBook book, Slot listRoot, FolderRow row)
    {
        // The contact list is narrow, so the swatches share whatever width the row has.
        var ui = Rows.Begin(listRoot, "ContactsTabOverhaul Folder Colours", RadiantUI_Constants.BG_COLOR, out var colors);
        foreach (var (_, hex) in FolderColors.Palette)
        {
            var swatch = Rows.Swatch(ui, colorX.FromHexCode(hex), () =>
            {
                book.SetColor(row.FolderId, hex);
                dialog.sortList = true;
            });
            row.Swatches.Add((swatch, hex));
        }
        Rows.SmallButton(ui, "Reset", 56f, () =>
        {
            book.SetColor(row.FolderId, null);
            dialog.sortList = true;
        });
        row.Colors = colors;
        row.Color = null;   // refresh the ✓ marks on the next placement
    }

    // The row under a folder header while it's being edited: rename, move up/down, delete (press twice).
    private static void BuildEditor(ContactsDialog dialog, State state, FolderBook book, Slot listRoot, FolderRow row, string name)
    {
        var ui = Rows.Begin(listRoot, "ContactsTabOverhaul Folder Editor", RadiantUI_Constants.BG_COLOR, out var editor);
        Rows.NameField(ui, name, text =>
        {
            book.Rename(row.FolderId, text);
            dialog.sortList = true;
        });
        Rows.SmallButton(ui, "▲", 32f, () => { book.Move(row.FolderId, -1); dialog.sortList = true; });
        Rows.SmallButton(ui, "▼", 32f, () => { book.Move(row.FolderId, +1); dialog.sortList = true; });
        row.Delete = Rows.SmallButton(ui, "Delete", 96f, () =>
        {
            if (!row.DeleteArmed)
            {
                row.DeleteArmed = true;
                row.Delete!.Label.Content.Value = "Really?";
                row.Delete.SetColors(RadiantUI_Constants.Hero.RED);
                return;
            }
            book.Delete(row.FolderId);
            state.EditingFolderId = null;
            dialog.sortList = true;
        });
        row.Editor = editor;
    }

    private static Slot BuildDivider(Slot listRoot)
    {
        var ui = Rows.Begin(listRoot, "ContactsTabOverhaul Divider", RadiantUI_Constants.BG_COLOR, out var row);
        Rows.Label(ui, "Contacts").Color.Value = RadiantUI_Constants.Neutrals.MIDLIGHT;
        return row;
    }

    private static void DestroyRows(State state)
    {
        DestroySlot(ref state.Toolbar);
        DestroySlot(ref state.Divider);
        foreach (var row in state.Folders.Values) DestroyFolderRow(row);
        state.Folders.Clear();
        state.Placement.Clear();
        state.OurRows.Clear();
        state.EditingFolderId = null;
    }

    private static void DestroyFolderRow(FolderRow row)
    {
        if (!row.Header.IsRemoved) row.Header.Destroy();
        if (row.Editor is { IsRemoved: false }) row.Editor.Destroy();
        if (row.Colors is { IsRemoved: false }) row.Colors.Destroy();
    }

    private static void DestroySlot(ref Slot? slot)
    {
        if (slot is { IsRemoved: false }) slot.Destroy();
        slot = null;
    }

    // ---- ordering and filtering -------------------------------------------------------------------------------------

    private static string Arrow(bool collapsed) => collapsed ? "▶" : "▼";

    public static bool IsOnline(ContactItem item) => IsOnline(item.Data);

    // Headless sessions may report no OnlineStatus at all (null); a live headless session still counts as online.
    // (An offline contact gets a placeholder status with OnlineStatus = Offline and SessionType = Unknown.)
    public static bool IsOnline(ContactData? data) => data?.CurrentStatus is { } status &&
        (status.OnlineStatus is OnlineStatus.Sociable or OnlineStatus.Online or OnlineStatus.Away or OnlineStatus.Busy ||
         status.OnlineStatus == null && status.SessionType == UserSessionType.Headless);

    // Cloud times arrive as UTC; anything marked local is converted so it compares correctly with DateTime.UtcNow.
    private static DateTime ToUtc(DateTime time) => time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time;

    // Only real, accepted contacts go in Offline or Inactive: not you, not the Resonite bot, not pending requests
    // (those stay in the main list, where the engine shows them near the top).
    private static bool IsMutualContact(ContactsDialog dialog, Contact contact) =>
        contact.ContactStatus == ContactStatus.Accepted && contact.IsAccepted && !contact.IsSelfContact &&
        contact.ContactUserId != dialog.Cloud.Platform.AppUserId;

    // Someone sent you a contact request you haven't answered. Counted as an unread message (DialogPatches).
    internal static bool IsIncomingRequest(Contact? contact) => contact?.ContactStatus == ContactStatus.Requested;

    // Inside a folder: online members first, then the engine's usual order.
    private static int CompareInFolder(ContactItem a, ContactItem b)
    {
        int online = -IsOnline(a).CompareTo(IsOnline(b));
        return online != 0 ? online : CompareLikeEngine(a, b);
    }

    // The engine's own order (ContactsDialog.OnCommonUpdate): unread messages first, then the status group from
    // GetOrderNumber (sociable, online, requests, away, busy, offline, migrated), then most recent message, then name.
    // GetOrderNumber is private, but the publicized reference lets us call it, so we follow the engine if it changes.
    // Names compare by the current culture, as the engine's string.CompareTo does (so "émilie" sits next to "emma").
    private static int CompareLikeEngine(ContactItem a, ContactItem b)
    {
        int unread = -a.HasMessages.CompareTo(b.HasMessages);
        if (unread != 0) return unread;
        int group = ContactsDialog.GetOrderNumber(a).CompareTo(ContactsDialog.GetOrderNumber(b));
        if (group != 0) return group;
        int recent = -a.Contact.LatestMessageTime.CompareTo(b.Contact.LatestMessageTime);
        return recent != 0 ? recent : string.Compare(a.Contact.ContactUsername, b.Contact.ContactUsername, StringComparison.CurrentCulture);
    }

    // The engine's search rule (ContactsDialog.SearchTextChanged): the trimmed, lower-cased term must start the
    // username (any case) or one of the contact's alternate names.
    private static string SearchTerm(ContactsDialog dialog) => dialog._searchBar.Target?.TargetString?.Trim().ToLower() ?? "";

    // Called when a row's alternate names are about to be replaced, so the cached copy is rebuilt on the next search.
    public static void ForgetSearchNames(ContactItem item)
    {
        if (item._dialog != null && States.TryGetValue(item._dialog, out var state)) state.SearchNames.Remove(item);
    }

    // Same rule as the engine, over each contact's alternate names with duplicates removed, cached until the names
    // change (ForgetSearchNames) or the list changes length.
    private static bool Matches(State state, ContactItem item, string term)
    {
        if (item.Username.StartsWith(term, StringComparison.InvariantCultureIgnoreCase)) return true;
        int count = item._alternateNames.Count;
        if (!state.SearchNames.TryGetValue(item, out var cached) || cached.Count != count)
            state.SearchNames[item] = cached = (count, item.AlternateNames.Distinct().ToArray());
        foreach (var name in cached.Names)
            if (name.StartsWith(term, StringComparison.InvariantCulture)) return true;
        return false;
    }

    // Only writes when the value changes: every write fires change events and re-activates everything inside the
    // row, even if the value is the same. Returns whether it changed.
    private static bool SetActive(Slot slot, bool active)
    {
        if (slot.ActiveSelf == active) return false;
        slot.ActiveSelf = active;
        return true;
    }

    private static void SetText(Text text, string value)
    {
        if (text.Content.Value != value) text.Content.Value = value;
    }
}
