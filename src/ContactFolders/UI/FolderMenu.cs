using System;
using System.Threading.Tasks;
using ContactFolders.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactFolders;

// The "Pin" and "Folders…" buttons among the selected contact's actions (Invite, Remove, …), and the context menu
// that "Folders…" opens.
//
// The context menu is the same radial menu the game uses elsewhere (e.g. the world orb's "Really delete?").
// Userspace.OpenContextMenu opens it at the hand/laser that pressed the button and calls us back to fill it.
internal static class FolderMenu
{
    // Called right after the engine rebuilds the action buttons (ContactsDialog.UpdateSelectedContactUI). Its builder,
    // `actionsUi`, is left nested in the horizontal button row, so a button added here lands at the end of that row.
    public static void AddButton(ContactsDialog dialog)
    {
        var contact = dialog.SelectedContact;
        string? owner = dialog.Cloud.CurrentUserID;
        if (contact == null || owner == null || contact.IsSelfContact) return;
        if (!dialog._contactItems.ContainsKey(contact.ContactUserId)) return;   // search results aren't contacts yet

        string contactId = contact.ContactUserId;
        var book = FolderBook.For(owner);
        var pin = dialog.actionsUi.Button((LocaleString)PinLabel(book.IsPinned(contactId)));
        pin.LocalPressed += (_, _) => Guard.Run("pinning a contact", () =>
        {
            bool pinned = !book.IsPinned(contactId);
            book.SetPinned(contactId, pinned);
            pin.Label.Content.Value = PinLabel(pinned);
            dialog.sortList = true;
        });

        var button = dialog.actionsUi.Button((LocaleString)"Folders…");
        button.LocalPressed += (_, data) => Guard.Run("opening the Folders menu", () => Open(dialog, owner, contactId, data.source.Slot));
    }

    private static string PinLabel(bool pinned) => pinned ? "Unpin" : "Pin";

    private static void Open(ContactsDialog dialog, string owner, string contactId, Slot pointer)
    {
        var book = FolderBook.For(owner);
        Userspace.OpenContextMenu(pointer, new ContextMenuOptions { disableFlick = true }, menu =>
        {
            Guard.Run("filling the Folders menu", () => Fill(dialog, book, contactId, menu));
            return Task.CompletedTask;
        });
    }

    private static void Fill(ContactsDialog dialog, FolderBook book, string contactId, ContextMenu menu)
    {
        string? current = book.FolderOf(contactId);

        void Add(string label, colorX color, Action onPress)
        {
            colorX? tint = color;
            Uri noIcon = null!;
            menu.AddItem((LocaleString)label, noIcon, in tint).Button.LocalPressed += (_, _) =>
                Guard.Run("a Folders menu item", () =>
                {
                    onPress();
                    menu.Close();
                    dialog.sortList = true;
                });
        }

        if (book.Folders.Count == 0)
            Add("No folders yet: use + New folder", colorX.Gray, () => { });
        foreach (var folder in book.Folders)
        {
            string folderId = folder.Id;
            bool here = folderId == current;
            Add(here ? "✓ " + folder.Name : folder.Name, here ? RadiantUI_Constants.Hero.GREEN : RadiantUI_Constants.Hero.PURPLE,
                () => book.Assign(contactId, folderId));
        }
        if (current != null)
            Add("Remove from folder", RadiantUI_Constants.Hero.ORANGE, () => book.Assign(contactId, null));
        Add("Cancel", colorX.Gray, () => { });
    }
}
