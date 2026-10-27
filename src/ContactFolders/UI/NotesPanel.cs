using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ContactFolders.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactFolders;

// The notes panel: a text box for your own notes about the selected contact, laid over the messages column.
// The notes icon (ContactActions) opens and closes it; picking another contact while it's open shows their note.
//
// How it's placed: the messages column is a plain RectTransform holding the message list and the send box. A new
// child stretched to fill it (anchors 0..1) covers it, and since UIX draws children in order, giving it the largest
// OrderOffset draws it on top. Hiding it (ActiveSelf = false) shows the messages again, untouched.
internal static class NotesPanel
{
    private sealed class State
    {
        public Slot? Panel;
        public TextField? Field;
        public Text? Title;
        public string? ContactId;
        public bool Open;
        public bool Loading;   // true while we fill the text box ourselves, so that isn't saved as an edit
        public Image? Icon;
        public Func<colorX>? IconTint;
    }

    private static readonly ConditionalWeakTable<ContactsDialog, State> States = new();

    // The notes icon is rebuilt with the rest of the action row; remember the current one so it can be recoloured.
    public static void SetIcon(ContactsDialog dialog, Image icon, Func<colorX> tint)
    {
        var state = States.GetValue(dialog, _ => new State());
        state.Icon = icon;
        state.IconTint = tint;
    }

    public static void Toggle(ContactsDialog dialog)
    {
        var state = States.GetValue(dialog, _ => new State());
        if (state.Open) Close(state);
        else Open(dialog, state);
    }

    // After the selection changes: follow it while open, close when nothing (or yourself) is selected.
    public static void SelectionChanged(ContactsDialog dialog)
    {
        if (!States.TryGetValue(dialog, out var state) || !state.Open) return;
        var contact = dialog.SelectedContact;
        if (contact == null || contact.IsSelfContact || !dialog._contactItems.ContainsKey(contact.ContactUserId)) Close(state);
        else if (contact.ContactUserId != state.ContactId) Show(dialog, state, contact.ContactUserId, contact.ContactUsername);
    }

    // Hides the panel without touching anything else; used when the mod switches itself off.
    public static void Teardown(ContactsDialog dialog)
    {
        if (States.TryGetValue(dialog, out var state)) Close(state);
    }

    private static void Open(ContactsDialog dialog, State state)
    {
        var contact = dialog.SelectedContact;
        if (contact == null) return;
        state.Panel ??= Build(dialog, state);
        Show(dialog, state, contact.ContactUserId, contact.ContactUsername);
        state.Panel.ActiveSelf = true;
        state.Open = true;
    }

    private static void Close(State state)
    {
        if (state.Panel is { IsRemoved: false, ActiveSelf: true }) state.Panel.ActiveSelf = false;
        state.Open = false;
    }

    private static void Show(ContactsDialog dialog, State state, string contactId, string? username)
    {
        string? owner = dialog.Cloud.CurrentUserID;
        if (owner == null || state.Field == null || state.Title == null) return;
        state.ContactId = contactId;
        state.Title.Content.Value = "Notes: " + (username ?? contactId);
        state.Loading = true;
        try { state.Field.TargetString = FolderBook.For(owner).GetNote(contactId); }
        finally { state.Loading = false; }
    }

    // Saves on every change, so nothing is lost if the panel is closed or the game quits mid-edit.
    private static void Save(ContactsDialog dialog, State state, string text)
    {
        string? owner = dialog.Cloud.CurrentUserID;
        if (state.Loading || owner == null || state.ContactId == null) return;
        FolderBook.For(owner).SetNote(state.ContactId, text);
        if (state.Icon is { IsRemoved: false } && state.IconTint != null) state.Icon.Tint.Value = state.IconTint();
    }

    private static Slot Build(ContactsDialog dialog, State state)
    {
        var column = CommonAncestor(dialog._messagesScrollRect.Target.Slot, dialog._sendMessageButton.Target.Slot)
                     ?? throw new InvalidOperationException("Could not find the messages column.");
        var root = column.AddSlot("ContactFolders Notes");
        var rect = root.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = float2.Zero;
        rect.AnchorMax.Value = float2.One;
        root.OrderOffset = long.MaxValue / 2;   // last child = drawn on top of the messages

        var ui = new UIBuilder(root);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        // The same rounded dark panel the dialog uses for its own columns.
        var background = ui.Panel(RadiantUI_Constants.BG_COLOR);
        background.RectTransform.OffsetMin.Value = float2.One * 2f;
        background.RectTransform.OffsetMax.Value = float2.One * -2f;
        background.Sprite.Target = ui.Style.ButtonSprite;
        background.NineSliceSizing.Value = ui.Style.NineSliceSizing;

        ui.VerticalLayout(6f, 8f);
        ui.Style.MinHeight = 32f;
        ui.Style.FlexibleHeight = -1f;
        state.Title = ui.Text((LocaleString)"Notes", bestFit: true, Alignment.MiddleLeft);
        state.Title.ParseRichText.Value = false;
        ui.Style.MinHeight = 20f;
        var hint = ui.Text((LocaleString)"Only you can see these. Enter finishes, Shift+Enter starts a new line.",
            bestFit: true, Alignment.MiddleLeft);
        hint.Color.Value = RadiantUI_Constants.Neutrals.MIDLIGHT;

        ui.Style.MinHeight = 64f;
        ui.Style.FlexibleHeight = 1f;
        ui.Style.ButtonTextAlignment = Alignment.TopLeft;
        var field = ui.TextField("", parseRTF: false, promptText: (LocaleString)"Write a note about this contact…");
        field.Text.AutoSize = false;
        field.Text.Size.Value = 24f;
        field.Text.Align = Alignment.TopLeft;
        var editor = field.Editor.Target;
        editor.LocalEditingChanged += e => Guard.Run("saving a note", () => Save(dialog, state, e.TargetString ?? ""));
        editor.LocalEditingFinished += e => Guard.Run("saving a note", () => Save(dialog, state, e.TargetString ?? ""));
        state.Field = field;
        return root;
    }

    // The closest slot that contains both a and b.
    private static Slot? CommonAncestor(Slot a, Slot b)
    {
        var above = new HashSet<Slot>();
        for (var s = a; s != null; s = s.Parent) above.Add(s);
        for (var s = b; s != null; s = s.Parent)
            if (above.Contains(s)) return s;
        return null;
    }
}
