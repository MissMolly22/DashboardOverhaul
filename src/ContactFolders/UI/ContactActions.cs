using System;
using ContactFolders.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactFolders;

// Our buttons among the selected contact's actions (Invite, Remove, …): Pin, Folders… and the notes icon.
//
// Called right after the engine rebuilds the action buttons (ContactsDialog.UpdateSelectedContactUI), which happens
// whenever the selection or that contact changes. The engine leaves its builder, `actionsUi`, nested in the
// horizontal button row, so buttons added here land at the end of that row.
internal static class ContactActions
{
    private const float IconWidth = 48f;

    public static void Add(ContactsDialog dialog)
    {
        var contact = dialog.SelectedContact;
        string? owner = dialog.Cloud.CurrentUserID;
        NotesPanel.SelectionChanged(dialog);
        if (contact == null || owner == null || contact.IsSelfContact) return;
        if (!dialog._contactItems.ContainsKey(contact.ContactUserId)) return;   // search results aren't contacts yet

        string contactId = contact.ContactUserId;
        var book = FolderBook.For(owner);
        var ui = dialog.actionsUi;

        var pin = ui.Button((LocaleString)PinLabel(book.IsPinned(contactId)));
        pin.LocalPressed += (_, _) => Guard.Run("pinning a contact", () =>
        {
            bool pinned = !book.IsPinned(contactId);
            book.SetPinned(contactId, pinned);
            pin.Label.Content.Value = PinLabel(pinned);
            dialog.sortList = true;
        });

        var folders = ui.Button((LocaleString)"Folders…");
        folders.LocalPressed += (_, data) =>
            Guard.Run("opening the Folders menu", () => FolderMenu.Open(dialog, owner, contactId, data.source.Slot));

        var (_, noteIcon) = IconButton(ui, OfficialAssets.Common.Icons.Note, NoteTint(book, contactId), () =>
            NotesPanel.Toggle(dialog));
        NotesPanel.SetIcon(dialog, noteIcon, () => NoteTint(book, contactId));
    }

    private static string PinLabel(bool pinned) => pinned ? "Unpin" : "Pin";

    // White normally; cyan when there's a note for this contact.
    private static colorX NoteTint(FolderBook book, string contactId) =>
        book.HasNote(contactId) ? RadiantUI_Constants.Hero.CYAN : colorX.White;

    // A square button showing one of the game's icons. Returns the button and the icon image (to recolour it later).
    // The row's style is shared with the engine's own buttons, so the width is set only for this button.
    public static (Button Button, Image Icon) IconButton(UIBuilder ui, Uri icon, colorX tint, Action onPress)
    {
        float minWidth = ui.Style.MinWidth, preferredWidth = ui.Style.PreferredWidth;
        ui.Style.MinWidth = ui.Style.PreferredWidth = IconWidth;
        try
        {
            var button = ui.Button(icon, RadiantUI_Constants.BUTTON_COLOR, tint);
            button.LocalPressed += (_, _) => Guard.Run("an icon button", onPress);
            var image = button.Slot[0].GetComponent<Image>();
            return (button, image);
        }
        finally
        {
            ui.Style.MinWidth = minWidth;
            ui.Style.PreferredWidth = preferredWidth;
        }
    }
}
