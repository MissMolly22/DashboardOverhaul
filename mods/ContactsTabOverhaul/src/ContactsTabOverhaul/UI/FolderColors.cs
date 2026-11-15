using System.Collections.Generic;
using ContactsTabOverhaul.Model;
using Elements.Core;
using FrooxEngine;

namespace ContactsTabOverhaul;

// The colours a folder header can have. All are dark, muted tones like the dash's own "Sub" colours (the first five
// are exactly those), so the white header text stays readable on every one.
internal static class FolderColors
{
    public static readonly IReadOnlyList<(string Name, string Hex)> Palette =
    [
        ("Purple", "#492f64"),
        ("Blue", "#2c3b6e"),
        ("Cyan", "#284c5d"),
        ("Green", "#24512c"),
        ("Yellow", "#484a2c"),
        ("Orange", "#5c4024"),
        ("Red", "#5d323a"),
        ("Pink", "#5e2f55"),
        ("Grey", "#3b3f4a"),
    ];

    // The colour a folder has when none was chosen.
    public static colorX Default(string folderId) => folderId switch
    {
        FolderBook.InactiveId => RadiantUI_Constants.Sub.PURPLE.SetA(0.5f),
        FolderBook.HeadlessId => RadiantUI_Constants.Sub.CYAN,
        FolderBook.OfflineId => colorX.FromHexCode("#3b3f4a"),   // the palette's grey
        _ => RadiantUI_Constants.Sub.PURPLE,
    };

    public static colorX For(FolderBook book, string folderId) =>
        book.GetColor(folderId) is { } hex ? colorX.FromHexCode(hex) : Default(folderId);
}
