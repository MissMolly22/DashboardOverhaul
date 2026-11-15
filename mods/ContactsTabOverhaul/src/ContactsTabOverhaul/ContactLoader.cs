using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using ContactsTabOverhaul.Model;
using FrooxEngine;
using ResoniteModLoader;
using SkyFrost.Base;

namespace ContactsTabOverhaul;

// Spreads the first build of the contact list over several frames, so opening Contacts for the first time doesn't
// freeze the game. (Idea from SmoothContacts by markn2000, MIT; this version defers with a prefix instead of
// rewriting the method's IL, and builds the rows you'll see first first.)
//
// How the engine builds the list: ContactsDialog.OnAttach runs once, the first time the Contacts tab is shown, and
// calls UpdateContactItem for every contact. Each call builds a full row (avatar, name, status, Join button: a few
// dozen slots and components), all in that one frame. While OnAttach is running we let UpdateContactItem queue the
// contact instead, then create rows from the queue in OnCommonUpdate within a small time budget per frame.
internal static class ContactLoader
{
    private sealed class Loading
    {
        public readonly Dictionary<string, ContactData> Queued = [];
        public Queue<string>? Order;   // creation order, decided on the first frame after OnAttach
        public bool Attaching = true;
        public bool Creating;
        public readonly Stopwatch Timer = Stopwatch.StartNew();
        public int Frames, Created;
    }

    private static readonly ConditionalWeakTable<ContactsDialog, Loading> Loads = new();

    public static void BeginAttach(ContactsDialog dialog)
    {
        if (ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.BatchLoading) != false) Loads.AddOrUpdate(dialog, new Loading());
    }

    public static void EndAttach(ContactsDialog dialog)
    {
        if (!Loads.TryGetValue(dialog, out var loading)) return;
        loading.Attaching = false;
        if (loading.Queued.Count == 0) Loads.Remove(dialog);
    }

    // Prefix on UpdateContactItem. Returns true if the contact was queued, so the original should be skipped.
    public static bool TryDefer(ContactsDialog dialog, ContactData data)
    {
        if (!Loads.TryGetValue(dialog, out var loading) || loading.Creating) return false;
        if (dialog._contactItems.ContainsKey(data.UserId)) return false;   // already built: a normal live update
        if (data.Contact.ShouldBeHidden)
        {
            loading.Queued.Remove(data.UserId);   // the original removes hidden contacts; nothing built yet to remove
            return false;
        }
        // A live update for a contact still waiting just replaces the queued data.
        if (loading.Queued.TryAdd(data.UserId, data)) loading.Order?.Enqueue(data.UserId);
        else loading.Queued[data.UserId] = data;
        return true;
    }

    // From OnCommonUpdate: builds rows until this frame's time budget is used (at least one row per frame).
    public static void Drain(ContactsDialog dialog)
    {
        if (!Loads.TryGetValue(dialog, out var loading) || loading.Attaching) return;
        loading.Order ??= Prioritize(dialog, loading.Queued);
        double budget = ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.LoadBudgetMs) ?? 3.0;
        var frame = Stopwatch.StartNew();
        int created = 0;
        loading.Frames++;
        while (loading.Order.Count > 0 && (created == 0 || frame.Elapsed.TotalMilliseconds < budget))
        {
            if (!loading.Queued.Remove(loading.Order.Dequeue(), out var data)) continue;   // built early, or hidden
            Create(dialog, loading, data);
            created++;
        }
        if (loading.Order.Count == 0) Finish(dialog, loading);
    }

    // Builds one contact's row now, e.g. when something asks the dialog to open that contact's page.
    public static void CreateNow(ContactsDialog dialog, string userId)
    {
        if (Loads.TryGetValue(dialog, out var loading) && loading.Queued.Remove(userId, out var data))
            Create(dialog, loading, data);
    }

    // Builds everything still queued, right away. Used when the mod switches itself off, so no contact is lost.
    public static void Flush(ContactsDialog dialog)
    {
        if (!Loads.TryGetValue(dialog, out var loading)) return;
        Loads.Remove(dialog);
        foreach (var data in loading.Queued.Values) dialog.UpdateContactItem(data);
        loading.Queued.Clear();
    }

    private static void Create(ContactsDialog dialog, Loading loading, ContactData data)
    {
        loading.Creating = true;
        try
        {
            dialog.UpdateContactItem(data);
            loading.Created++;
        }
        finally
        {
            loading.Creating = false;
        }
    }

    private static void Finish(ContactsDialog dialog, Loading loading)
    {
        Loads.Remove(dialog);
        ResoniteMod.Msg($"Built {loading.Created} contact rows over {loading.Frames} frames " +
                        $"({loading.Timer.Elapsed.TotalSeconds:F1} s after the Contacts screen opened).");
    }

    // The rows most likely to be on screen first: unread messages and contact requests, then pinned, then your folders,
    // then online.
    private static Queue<string> Prioritize(ContactsDialog dialog, Dictionary<string, ContactData> queued)
    {
        string? owner = dialog.Cloud.CurrentUserID;
        var book = owner != null ? FolderBook.For(owner) : null;
        var keys = new List<(int Unread, int Section, int Offline, string Id)>();
        foreach (var (id, data) in queued)
        {
            bool unreadNow = (dialog.Cloud.Messages.GetUserMessages(id)?.UnreadCount ?? 0) > 0 || ListLayout.IsIncomingRequest(data.Contact);
            int unread = unreadNow ? 0 : 1;
            int section = book == null ? 2 : book.IsPinned(id) ? 0 : book.FolderOf(id) != null ? 1 : 2;
            int offline = ListLayout.IsOnline(data) ? 0 : 1;
            keys.Add((unread, section, offline, id));
        }
        keys.Sort();
        var order = new Queue<string>(keys.Count);
        foreach (var key in keys) order.Enqueue(key.Id);
        return order;
    }
}
