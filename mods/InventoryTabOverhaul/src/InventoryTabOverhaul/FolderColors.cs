using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using InventoryTabOverhaul.Storage;

namespace InventoryTabOverhaul;

// The colours a folder tile can have (picked in the details panel; kept on this computer only, see Places). Each has
// a dark, muted tile colour like the game's own yellow folder tile, and a bright name colour that reads well on it.
internal static class FolderColors
{
    public static readonly IReadOnlyList<(string Name, string Tile, string Text)> Palette =
    [
        ("Purple", "#492f64", "#d3b0ff"),
        ("Blue", "#2c3b6e", "#a9c1ff"),
        ("Light Blue", "#3a5a8c", "#d2e4ff"),   // a soft periwinkle blue: cyan is reserved for public/shared folders
        ("Green", "#24512c", "#9cf2ac"),
        ("Orange", "#5c4024", "#ffc58a"),
        ("Red", "#5d323a", "#ff9fab"),
        ("Pink", "#5e2f55", "#ffa8ea"),
        ("Grey", "#3b3f4a", "#d6d9e0"),
    ];

    public static (colorX Tile, colorX Text)? For(Place? place)
    {
        if (place == null || Places.FolderColor(place) is not { } name) return null;
        if (name == "Cyan") name = "Light Blue";   // the first test build offered cyan
        foreach (var entry in Palette)
            if (entry.Name == name) return (colorX.FromHexCode(entry.Tile), colorX.FromHexCode(entry.Text));
        return null;
    }

    // Shared folders (links, cyan in the game) and public folders keep the game's look so they stay recognisable;
    // only ordinary private folders take a custom colour.
    public static bool CanColor(RecordDirectory directory) =>
        !directory.IsLink && directory.EntryRecord?.IsPublic != true;

    // Applied after the game colours a tile (InventoryBrowser.ProcessItem).
    public static void Apply(InventoryItemUI item)
    {
        if (item.Directory == null || !CanColor(item.Directory)) return;
        if (For(BrowserPatches.PlaceOf(item.Directory)) is not var (tile, text)) return;
        if (item.NormalColor.Value != tile) item.NormalColor.Value = tile;
        if (item.NormalText.Value != text) item.NormalText.Value = text;
    }
}
