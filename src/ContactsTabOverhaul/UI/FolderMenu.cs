using System;
using System.Threading.Tasks;
using ContactsTabOverhaul.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// The context menu that the "Folders…" button (ContactActions) opens.
//
// It is the same radial menu the game uses elsewhere (e.g. the world orb's "Really delete?").
// Userspace.OpenContextMenu opens it at the hand/laser that pressed the button and calls us back to fill it.
internal static class FolderMenu
{
    public static void Open(ContactsDialog dialog, string owner, string contactId, Slot pointer)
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
