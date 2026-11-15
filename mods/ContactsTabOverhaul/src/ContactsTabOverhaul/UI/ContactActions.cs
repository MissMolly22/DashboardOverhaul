using System;
using System.Collections.Generic;
using System.Linq;
using ContactsTabOverhaul.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// Reworks the selected contact's action row into:
//   [contact icon] [Invite] [Request invite] [gear] [pin] [notes] [Folders…]
// The engine's Add / Accept request button is hidden (the contact icon does that job), and its Remove / Ignore /
// Ban / Block buttons move into the gear panel.
//
// Called right after the engine rebuilds the action buttons (ContactsDialog.UpdateSelectedContactUI), which happens
// whenever the selection or that contact changes. The engine leaves its builder, `actionsUi`, nested in the
// horizontal button row (`_userActionsRoot`), so buttons added here land at the end of that row.
internal static class ContactActions
{
    private const float IconWidth = 48f;

    public static void Add(ContactsDialog dialog)
    {
        NotesPanel.SelectionChanged(dialog);
        SessionPanel.SelectionChanged(dialog);
        var contact = dialog.SelectedContact;
        string? owner = dialog.Cloud.CurrentUserID;
        var row = dialog._userActionsRoot.Target;
        if (contact == null || owner == null || contact.IsSelfContact || row == null)
        {
            GearPanel.Clear(dialog);
            return;
        }

        var ui = dialog.actionsUi;
        foreach (var button in row.GetComponentsInChildren<Button>())
            if (GearPanel.HandlerOf(button) == "OnAddContact") button.Slot.ActiveSelf = false;
        GearPanel.TakeButtons(dialog, row);
        GearPanel.AddViewToggles(dialog, FolderBook.For(owner), contact.ContactUserId);
        bool hasManageButtons = true;   // the personal space and nameplate switches are always there

        var contactIcon = ContactIcon.Add(dialog, ui, contact);
        if (hasManageButtons)
        {
            var (_, gearIcon) = IconButton(ui, OfficialAssets.Common.Icons.Gear, colorX.White, () => GearPanel.Toggle(dialog));
            GearPanel.SetIcon(dialog, gearIcon);
        }

        string contactId = contact.ContactUserId;
        if (dialog._contactItems.ContainsKey(contactId))   // search results aren't contacts yet: no pin/notes/folders
        {
            var book = FolderBook.For(owner);
            // The mod's own thumbtack (see Icons); the map pin stands in until it has loaded.
            Image? pinIcon = null;
            (_, pinIcon) = IconButton(ui, Icons.Thumbtack ?? OfficialAssets.Common.Icons.Pin, PinTint(book.IsPinned(contactId)), () =>
            {
                bool pinned = !book.IsPinned(contactId);
                book.SetPinned(contactId, pinned);
                pinIcon!.Tint.Value = PinTint(pinned);
                dialog.sortList = true;
            });
            if (Icons.Thumbtack == null)
                Icons.LoadThumbtack(dialog.Engine, () => dialog.RunSynchronously(() => Guard.Run("showing the thumbtack", () =>
                {
                    if (Icons.Thumbtack is { } tack && pinIcon is { IsRemoved: false })
                        pinIcon.Slot.GetComponent<StaticTexture2D>().URL.Value = tack;
                })));

            var (_, noteIcon) = IconButton(ui, Icons.Clipboard, NoteTint(book, contactId), () => NotesPanel.Toggle(dialog));
            NotesPanel.SetIcon(dialog, noteIcon, () => NoteTint(book, contactId));

            var folders = ui.Button((LocaleString)"Folders…");
            folders.LocalPressed += (_, data) =>
                Guard.Run("opening the Folders menu", () => FolderMenu.Open(dialog, owner, contactId, data.source.Slot));
        }

        PutFirst(row, contactIcon.Slot);
    }

    // Green when pinned, white when not.
    private static colorX PinTint(bool pinned) => pinned ? RadiantUI_Constants.Hero.GREEN : colorX.White;

    // White normally; cyan when there's a note for this contact.
    private static colorX NoteTint(FolderBook book, string contactId) =>
        book.HasNote(contactId) ? RadiantUI_Constants.Hero.CYAN : colorX.White;

    // The row's layout orders children by OrderOffset; renumber them with `first` at the front, the rest unchanged.
    private static void PutFirst(Slot row, Slot first)
    {
        var order = new List<Slot> { first };
        order.AddRange(row.Children.Where(c => c != first));
        for (int i = 0; i < order.Count; i++)
            if (order[i].OrderOffset != i * 100) order[i].OrderOffset = i * 100;
    }

    // A square, empty button for drawing an icon into (ContactIcon).
    public static Button SquareButton(UIBuilder ui) => WithWidth(ui, () => ui.Button());

    // A square button showing one of the game's icons. Returns the button and the icon image (to recolour it later).
    public static (Button Button, Image Icon) IconButton(UIBuilder ui, Uri icon, colorX tint, Action onPress)
    {
        var button = WithWidth(ui, () => ui.Button(icon, RadiantUI_Constants.BUTTON_COLOR, tint));
        button.LocalPressed += (_, _) => Guard.Run("an icon button", onPress);
        return (button, button.Slot[0].GetComponent<Image>());
    }

    // The row's style is shared with the engine's own buttons, so the width is changed only while building ours.
    private static Button WithWidth(UIBuilder ui, Func<Button> build)
    {
        float minWidth = ui.Style.MinWidth, preferredWidth = ui.Style.PreferredWidth;
        ui.Style.MinWidth = ui.Style.PreferredWidth = IconWidth;
        try { return build(); }
        finally
        {
            ui.Style.MinWidth = minWidth;
            ui.Style.PreferredWidth = preferredWidth;
        }
    }
}
