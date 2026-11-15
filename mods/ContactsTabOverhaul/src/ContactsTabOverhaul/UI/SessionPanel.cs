using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using SkyFrost.Base;

namespace ContactsTabOverhaul;

// The people panel: clicking a session tile in the middle column lists everyone in that session, over the sessions
// column. Present people first (green dot), then people who are away (grey). Clicking a person opens their contact
// page. Click the same tile again, or ✕, to close it.
//
// Where the list comes from: each SessionInfo the cloud sends already carries SessionUsers (name, user ID, present).
// The cloud only sends sessions you're allowed to see, and some leave the list empty, in which case the panel says so.
//
// The list is shown a page at a time (◀ ▶) rather than in a scroll area: a scroll area needs a Mask, and a mask in
// this panel stops the dialog's message list from drawing (see Overlay).
//
// Clicking a session tile runs the tile's own button, which calls SessionItem.OnSelected; the engine leaves that
// empty, and it's patched to open this panel. (SessionItemModal, if installed, adds a separate button on the
// thumbnail circle that opens the game's world details; the two don't overlap.)
internal static class SessionPanel
{
    private const int PageSize = 10;
    private const float RowHeight = 30f;

    private sealed class State
    {
        public Slot? Panel;
        public Text? Title;
        public Text? Subtitle;
        public Slot? List;
        public Slot? Pager;
        public Text? PageLabel;
        public string? SessionId;
        public string? ContactId;   // whose sessions were showing when it opened
        public List<SessionUser> Users = [];
        public int Page;
    }

    private static readonly ConditionalWeakTable<ContactsDialog, State> States = new();

    // SessionItem.OnSelected: open this session's people, or close the panel if it's already showing them.
    public static void Toggle(SessionItem item)
    {
        if (item.SessionInfo is not { } session || item.Slot.GetComponentInParents<ContactsDialog>() is not { } dialog) return;
        var state = States.GetValue(dialog, _ => new State());
        if (state.Panel is { IsRemoved: false, ActiveSelf: true } && state.SessionId == session.SessionId)
        {
            Close(state);
            return;
        }
        state.Panel ??= Build(dialog, state);
        state.ContactId = dialog.SelectedContact?.ContactUserId;
        state.Page = 0;
        Show(dialog, state, session);
        state.Panel.ActiveSelf = true;
    }

    // SessionItem.Update: the session's details (and so its people) were refreshed; follow along if it's showing.
    public static void SessionUpdated(SessionItem item)
    {
        if (item.SessionInfo is not { } session || item.Slot.GetComponentInParents<ContactsDialog>() is not { } dialog) return;
        if (States.TryGetValue(dialog, out var state) && state.Panel is { ActiveSelf: true } && state.SessionId == session.SessionId)
            Show(dialog, state, session);
    }

    // The engine rebuilds the action row whenever the selected contact changes or updates; close only when a
    // different contact is picked (their sessions replace the tiles).
    public static void SelectionChanged(ContactsDialog dialog)
    {
        if (States.TryGetValue(dialog, out var state) && state.Panel is { ActiveSelf: true } &&
            dialog.SelectedContact?.ContactUserId != state.ContactId)
            Close(state);
    }

    // The mod switched itself off.
    public static void Close(ContactsDialog dialog)
    {
        if (States.TryGetValue(dialog, out var state)) Close(state);
    }

    private static void Close(State state)
    {
        if (state.Panel is { IsRemoved: false, ActiveSelf: true }) state.Panel.ActiveSelf = false;
        state.SessionId = null;
    }

    private static void Show(ContactsDialog dialog, State state, SessionInfo session)
    {
        state.SessionId = session.SessionId;
        state.Users = (session.SessionUsers ?? [])
            .OrderByDescending(u => u.IsPresent)
            .ThenBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();
        state.Title!.Content.Value = session.Name ?? "Session";
        int present = state.Users.Count(u => u.IsPresent);
        state.Subtitle!.Content.Value = state.Users.Count == 0
            ? $"Host: {session.HostUsername}"
            : $"Host: {session.HostUsername}   ·   {present} here, {state.Users.Count - present} away";
        ShowPage(dialog, state);
    }

    private static int PageCount(State state) => Math.Max(1, (state.Users.Count + PageSize - 1) / PageSize);

    private static void ShowPage(ContactsDialog dialog, State state)
    {
        state.Page = Math.Clamp(state.Page, 0, PageCount(state) - 1);
        var list = state.List!;
        list.DestroyChildren();
        var ui = new UIBuilder(list);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Style.MinHeight = ui.Style.PreferredHeight = RowHeight;
        ui.Style.TextAutoSizeMax = 20f;
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        ui.Style.ButtonTextPadding = 8f;

        if (state.Users.Count == 0)
        {
            var none = ui.Text((LocaleString)"The list of people isn't available for this session.", bestFit: true, Alignment.MiddleLeft);
            none.Color.Value = RadiantUI_Constants.Neutrals.MIDLIGHT;
        }
        foreach (var user in state.Users.Skip(state.Page * PageSize).Take(PageSize))
        {
            string dot = user.IsPresent ? "<color=#59eb5c>●</color>" : "<color=#888888>●</color>";
            string name = user.IsPresent ? user.SanitizedUsername : $"<color=#aaaaaa>{user.SanitizedUsername}  (away)</color>";
            var row = ui.Button((LocaleString)$"{dot}  {name}");
            string? userId = user.UserID;
            if (!string.IsNullOrEmpty(userId))
                row.LocalPressed += (_, _) => Guard.Run("opening a contact from a session", () => dialog.OpenContactPage(userId));
        }

        bool paged = PageCount(state) > 1;
        if (state.Pager!.ActiveSelf != paged) state.Pager.ActiveSelf = paged;
        state.PageLabel!.Content.Value = $"{state.Page + 1} / {PageCount(state)}";
    }

    // Covers the sessions column. That column and the messages column are the two halves of the dialog's lower right
    // area, so it's the ancestor of the session list that sits beside the messages column.
    private static Slot Build(ContactsDialog dialog, State state)
    {
        var messages = Overlay.MessagesColumn(dialog);
        Slot? column = dialog._sessionsRoot.Target;
        while (column != null && column.Parent != messages.Parent) column = column.Parent;
        if (column == null) throw new InvalidOperationException("Could not find the sessions column.");

        var ui = Overlay.Create(column, "ContactsTabOverhaul People", float2.Zero, float2.One, long.MaxValue / 4, out var root);

        // Title row: session name and ✕.
        ui.Style.MinHeight = ui.Style.PreferredHeight = 32f;
        ui.Style.FlexibleHeight = -1f;
        ui.Style.ForceExpandWidth = false;
        ui.HorizontalLayout(4f);
        ui.Style.FlexibleWidth = 1f;
        state.Title = ui.Text((LocaleString)"", bestFit: true, Alignment.MiddleLeft);
        state.Title.Color.Value = RadiantUI_Constants.TEXT_COLOR;
        ui.Style.FlexibleWidth = -1f;
        ui.Style.MinWidth = ui.Style.PreferredWidth = 32f;
        var close = ui.Button(OfficialAssets.Common.Icons.Cross, RadiantUI_Constants.BUTTON_COLOR, colorX.White);
        close.LocalPressed += (_, _) => Guard.Run("closing the people panel", () => Close(state));
        ui.NestOut();
        ui.Style.MinWidth = ui.Style.PreferredWidth = -1f;
        ui.Style.ForceExpandWidth = true;

        ui.Style.MinHeight = ui.Style.PreferredHeight = 22f;
        state.Subtitle = ui.Text((LocaleString)"", bestFit: true, Alignment.MiddleLeft);
        state.Subtitle.ParseRichText.Value = false;
        state.Subtitle.Color.Value = RadiantUI_Constants.Neutrals.MIDLIGHT;

        // The people: a plain vertical list that takes the remaining height (one page of rows).
        ui.Style.MinHeight = ui.Style.PreferredHeight = -1f;
        ui.Style.FlexibleHeight = 1f;
        ui.VerticalLayout(4f, 0f, Alignment.TopLeft, forceExpandWidth: true, forceExpandHeight: false);
        state.List = ui.Root;
        ui.NestOut();

        // Pager: ◀  1 / 3  ▶ (hidden when everyone fits on one page).
        ui.Style.MinHeight = ui.Style.PreferredHeight = 32f;
        ui.Style.FlexibleHeight = -1f;
        ui.Style.ForceExpandWidth = false;
        ui.HorizontalLayout(4f);
        state.Pager = ui.Root;
        ui.Style.MinWidth = ui.Style.PreferredWidth = 40f;
        ui.Button((LocaleString)"◀").LocalPressed += (_, _) => Guard.Run("paging the people panel", () =>
        {
            state.Page--;
            ShowPage(dialog, state);
        });
        ui.Style.MinWidth = ui.Style.PreferredWidth = -1f;
        ui.Style.FlexibleWidth = 1f;
        state.PageLabel = ui.Text((LocaleString)"", bestFit: true, Alignment.MiddleCenter);
        ui.Style.FlexibleWidth = -1f;
        ui.Style.MinWidth = ui.Style.PreferredWidth = 40f;
        ui.Button((LocaleString)"▶").LocalPressed += (_, _) => Guard.Run("paging the people panel", () =>
        {
            state.Page++;
            ShowPage(dialog, state);
        });
        ui.NestOut();

        root.ActiveSelf = false;
        return root;
    }
}
