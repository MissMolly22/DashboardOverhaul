using System;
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
// Clicking a session tile runs the tile's own button, which calls SessionItem.OnSelected; the engine leaves that
// empty, and it's patched to open this panel. (SessionItemModal, if installed, adds a separate button on the
// thumbnail circle that opens the game's world details; the two don't overlap.)
internal static class SessionPanel
{
    private sealed class State
    {
        public Slot? Panel;
        public Text? Title;
        public Text? Subtitle;
        public Slot? List;
        public string? SessionId;
        public string? ContactId;   // whose sessions were showing when it opened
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
        Show(dialog, state, session);
        state.Panel.ActiveSelf = true;
    }

    // The engine rebuilds the action row whenever the selected contact changes or updates; close only when a
    // different contact is picked (their sessions replace the tiles).
    public static void SelectionChanged(ContactsDialog dialog)
    {
        if (States.TryGetValue(dialog, out var state) && state.Panel is { ActiveSelf: true } &&
            dialog.SelectedContact?.ContactUserId != state.ContactId)
            Close(state);
    }

    // SessionItem.Update: the session's details (and so its people) were refreshed; follow along if it's showing.
    public static void SessionUpdated(SessionItem item)
    {
        if (item.SessionInfo is not { } session || item.Slot.GetComponentInParents<ContactsDialog>() is not { } dialog) return;
        if (States.TryGetValue(dialog, out var state) && state.Panel is { ActiveSelf: true } && state.SessionId == session.SessionId)
            Show(dialog, state, session);
    }

    // A different contact was selected, or the mod switched itself off.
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
        var users = (session.SessionUsers ?? [])
            .OrderByDescending(u => u.IsPresent)
            .ThenBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();
        state.Title!.Content.Value = session.Name ?? "Session";
        int present = users.Count(u => u.IsPresent);
        state.Subtitle!.Content.Value = users.Count == 0
            ? $"Host: {session.HostUsername}"
            : $"Host: {session.HostUsername}   ·   {present} here, {users.Count - present} away";

        var list = state.List!;
        list.DestroyChildren();
        var ui = new UIBuilder(list);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Style.MinHeight = 32f;
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        if (users.Count == 0)
        {
            var none = ui.Text((LocaleString)"The list of people isn't available for this session.", bestFit: true, Alignment.MiddleLeft);
            none.Color.Value = RadiantUI_Constants.Neutrals.MIDLIGHT;
            return;
        }
        foreach (var user in users)
        {
            string dot = user.IsPresent ? "<color=#59eb5c>●</color>" : "<color=#888888>●</color>";
            string name = user.IsPresent ? user.SanitizedUsername : $"<color=#aaaaaa>{user.SanitizedUsername}  (away)</color>";
            var row = ui.Button((LocaleString)$"{dot}  {name}");
            string? userId = user.UserID;
            if (string.IsNullOrEmpty(userId)) continue;
            row.LocalPressed += (_, _) => Guard.Run("opening a contact from a session", () => dialog.OpenContactPage(userId));
        }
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
        ui.Style.MinHeight = 32f;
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
        ui.Style.MinHeight = 24f;
        state.Subtitle = ui.Text((LocaleString)"", bestFit: true, Alignment.MiddleLeft);
        state.Subtitle.ParseRichText.Value = false;
        state.Subtitle.Color.Value = RadiantUI_Constants.Neutrals.MIDLIGHT;

        // The people, in a scroll area like the dialog's own lists.
        ui.Style.MinHeight = -1f;
        ui.Style.FlexibleHeight = 1f;
        ui.Empty("People");
        ui.Nest();
        ui.ScrollArea();
        ui.VerticalLayout(4f);
        ui.FitContent(SizeFit.Disabled, SizeFit.PreferredSize);
        state.List = ui.Root;
        root.ActiveSelf = false;
        return root;
    }
}
