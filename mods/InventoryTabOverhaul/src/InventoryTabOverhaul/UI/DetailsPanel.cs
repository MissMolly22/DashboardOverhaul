using System;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using InventoryTabOverhaul.Storage;

namespace InventoryTabOverhaul.UI;

// The panel on the right of the folder view, the Inventory's "settings" area:
//
//   Search    text, scope and type filters (SearchBox; built once so typing isn't interrupted)
//   Sort      a drop-down: Default / Alphabetical / File Size / Types (applies to every folder)
//   Details   the selected item or folder: name, type, size, last changed, public or private
//             for a folder, its colour: 8 swatches and Reset (kept on this computer only)
//
// Like the sidebar it sits beside the folder view, which is narrowed from the right (see Sidebar for why that's safe),
// and it uses no scroll area. Sort and Details are rebuilt whenever the selection, sort or colours change; that's a
// few dozen UI elements, only on those clicks.
internal sealed class DetailsPanel
{
    private const string Name = "InventoryTabOverhaul Details";
    private const float RowHeight = 34f;
    private const float Gap = 6f;
    private const float TextSize = 22f;   // largest size for the detail lines, so long and short values match

    private readonly InventoryBrowser _browser;
    private readonly RectTransform _content;
    private readonly float2 _contentOffsetMax;
    private readonly Slot _slot;
    private Slot _body = null!;
    private SearchBox _searchBox = null!;
    private bool _sortOpen;

    public bool IsAlive => !_slot.IsRemoved && !_content.IsRemoved;

    private DetailsPanel(InventoryBrowser browser, RectTransform content, Slot slot)
    {
        _browser = browser;
        _content = content;
        _contentOffsetMax = content.OffsetMax.Value;
        _slot = slot;
    }

    public static DetailsPanel Create(InventoryBrowser browser, float width, Search search)
    {
        var content = browser._swapper.Target.Slot.GetComponent<RectTransform>()
                      ?? throw new InvalidOperationException("The folder view has no RectTransform.");
        var slot = content.Slot.Parent.AddSlot(Name);
        slot.PersistentSelf = false;
        var rect = slot.AttachComponent<RectTransform>();
        // Same vertical extent as the folder view, pinned to its right edge.
        rect.AnchorMin.Value = new float2(1f, content.AnchorMin.Value.y);
        rect.AnchorMax.Value = new float2(1f, content.AnchorMax.Value.y);
        rect.OffsetMin.Value = new float2(content.OffsetMax.Value.x - width, content.OffsetMin.Value.y);
        rect.OffsetMax.Value = new float2(content.OffsetMax.Value.x, content.OffsetMax.Value.y);

        var panel = new DetailsPanel(browser, content, slot);
        content.OffsetMax.Value = new float2(panel._contentOffsetMax.x - width - Gap, panel._contentOffsetMax.y);
        panel.BuildFrame(search);
        panel.Rebuild();
        return panel;
    }

    public void Remove()
    {
        if (!_slot.IsRemoved) _slot.Destroy();
        if (!_content.IsRemoved) _content.OffsetMax.Value = _contentOffsetMax;
    }

    // The background and the two parts: the search box (fixed) and the body (rebuilt).
    private void BuildFrame(Search search)
    {
        var ui = new UIBuilder(_slot);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Panel(Ui.SidebarBackground);
        ui.VerticalLayout(10f, 6f, Alignment.TopLeft).ForceExpandHeight.Value = false;
        Height(ui, 200f);
        var searchRoot = ui.Empty("Search");
        ui.Style.MinHeight = -1f;
        ui.Style.PreferredHeight = -1f;
        ui.Style.FlexibleHeight = 1f;
        _body = ui.Empty("Body");
        _searchBox = SearchBox.Build(searchRoot, search);
    }

    public void RefreshSearch() => _searchBox.Refresh();

    private bool _building;

    public void Rebuild()
    {
        // A rebuild asked for while one is under way (something it built reacted at once) waits a frame instead of
        // destroying the half-built panel.
        if (_building)
        {
            _browser.RunInUpdates(1, () => Guard.Run("refreshing the details", Rebuild));
            return;
        }
        _building = true;
        try { Build(); }
        finally { _building = false; }
    }

    private void Build()
    {
        _body.DestroyChildren();
        var ui = new UIBuilder(_body);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        var list = ui.VerticalLayout(3f, 0f, Alignment.TopLeft);
        list.ForceExpandHeight.Value = false;
        Height(ui, RowHeight);

        SortSection(ui);
        Height(ui, 10f);
        ui.Empty("Gap");
        Height(ui, RowHeight);
        DetailsSection(ui);
    }

    // ---- sort ----------------------------------------------------------------------------------------------------

    private void SortSection(UIBuilder ui)
    {
        Header(ui, OfficialAssets.Graphics.Icons.Dash.HamburgerMenu, Ui.LinkText, "Sort");
        var current = Places.Sort;
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        var dropdown = ui.Button((LocaleString)$"  {Sorter.Label(current)}   {(_sortOpen ? "▴" : "▾")}");
        Ui.UseBaseColor(dropdown, Ui.RowColor);
        dropdown.LocalPressed += (_, _) => Guard.Run("the sort menu", () => { _sortOpen = !_sortOpen; Rebuild(); });
        if (!_sortOpen) return;

        foreach (var mode in Enum.GetValues<SortMode>())
        {
            var option = ui.Button((LocaleString)$"      {Sorter.Label(mode)}");
            Ui.UseBaseColor(option, mode == current ? Ui.RowActive : Ui.Hex("#1b1e25"));
            option.LocalPressed += (_, _) => Guard.Run("the sort menu", () =>
            {
                _sortOpen = false;
                Places.SetSort(mode);   // Changed → every browser re-sorts and redraws this panel
            });
        }
    }

    // ---- details -------------------------------------------------------------------------------------------------

    private void DetailsSection(UIBuilder ui)
    {
        Header(ui, OfficialAssets.Graphics.Icons.General.EditText, Ui.LinkText, "Details");
        var selected = _browser.SelectedInventoryItem;
        if (selected == null)
        {
            Hint(ui, "Select an item or folder to see its details.");
            return;
        }

        Height(ui, RowHeight * 1.6f);
        var title = ui.Text((LocaleString)$"<b>{selected.ItemName}</b>", bestFit: true, Alignment.MiddleLeft);
        title.Color.Value = colorX.White;
        title.AutoSizeMax.Value = 30f;
        RenameRow(ui, selected);
        Height(ui, RowHeight * 0.8f);

        var record = selected.Item ?? selected.Directory?.EntryRecord;
        if (selected.Item != null)
        {
            Line(ui, "Type", Kinds.Name(Kinds.Of(selected.Item)));
            long bytes = selected.Item.AssetManifest?.Sum(a => a.Bytes) ?? 0;
            if (bytes > 0) Line(ui, "Size", UnitFormatting.FormatBytes(bytes));
        }
        else if (selected.Directory != null)
        {
            Line(ui, "Type", selected.Directory.IsLink ? "Link to a folder" : "Folder");
            // Everything in it, subfolders included (not what's inside shared links). Counted in the background.
            var folder = selected.Directory;
            if (folder.IsLink)
            {
                if (folder.CurrentLoadState != RecordDirectory.LoadState.NotLoaded)
                    Line(ui, "Contains", $"{folder.Subdirectories.Count} folders, {folder.Records.Count} items");
            }
            else if (FolderCount.Of(folder) is { } totals)
                Line(ui, "Contains", $"{totals.Items} items, {totals.Folders} folders (with subfolders)");
            else
            {
                Line(ui, "Contains", "Counting…");
                FolderCount.Start(_browser, folder, () =>
                {
                    if (!_browser.IsRemoved && _browser.SelectedInventoryItem?.Directory == folder) Rebuild();
                });
            }
        }
        // Where it lives; mostly useful in search results, where two "Textures" folders can sit side by side.
        string? location = selected.Directory?.ParentDirectory is { } parent
            ? string.Join(" / ", parent.GetChainFromRoot().Select(d => d.Name))
            : selected.Item?.Path?.Replace("\\", " / ");
        if (!string.IsNullOrEmpty(location)) Line(ui, "In", location!);
        if (record != null)
        {
            if (record.LastModificationTime > DateTime.MinValue)
                Line(ui, "Changed", record.LastModificationTime.ToLocalTime().ToString("d MMM yyyy, HH:mm"));
            Line(ui, "Visibility", record.IsPublic ? "Public" : "Private");
        }
        Height(ui, RowHeight);

        if (selected.Directory is { } directory)
        {
            if (!FolderColors.CanColor(directory)) Hint(ui, "Public and shared folders keep their cyan colour.");
            else if (BrowserPatches.PlaceOf(directory) is { } place) ColorPicker(ui, place);
        }
    }

    // [ name as typed (rich-text tags shown, so they can be edited) ] [Rename]
    // Only in your own (or a writable group's) folders, and not in search results.
    private void RenameRow(UIBuilder ui, InventoryItemUI selected)
    {
        var here = _browser.CurrentDirectory;
        if (here is not { CanWrite: true } || here.OwnerId == "NONE") return;
        if (selected.Directory is { } folder && FolderMover.IsPublic(folder))
        {
            Hint(ui, "Public folders can't be renamed or moved: links to them would stop working.");
            return;
        }
        string current = selected.Item?.Name ?? selected.Directory?.Name ?? "";

        Height(ui, RowHeight);
        ui.HorizontalLayout(3f, 0f).ForceExpandWidth.Value = false;
        Ui.Flexible(ui);
        var field = ui.TextField(current, parseRTF: false);
        Ui.Fixed(ui, 82f);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var rename = ui.Button((LocaleString)"Rename");
        Ui.UseBaseColor(rename, Ui.RowActive);
        rename.LocalPressed += (_, _) => Guard.Run("renaming", () =>
        {
            string name = (field.TargetString ?? "").Trim();
            if (name.Length == 0 || name == current) return;
            if (selected.Item != null) FolderMover.RenameItem(_browser, selected.Item, name);
            else if (selected.Directory != null) FolderMover.AskRename(_browser, selected.Directory, name);
        });
        ui.NestOut();
        Ui.Flexible(ui);
    }

    // Eight swatches and Reset, three to a row. The chosen one is marked with a tick.
    private void ColorPicker(UIBuilder ui, Place place)
    {
        Height(ui, 8f);
        ui.Empty("Gap");
        Height(ui, RowHeight * 0.8f);
        var label = ui.Text((LocaleString)"Folder colour", bestFit: true, Alignment.MiddleLeft);
        label.Color.Value = Ui.DimText;
        label.AutoSizeMax.Value = TextSize;

        string? chosen = Places.FolderColor(place);
        var swatches = FolderColors.Palette.Select(p => ((string?)p.Name, Ui.Hex(p.Tile), Ui.Hex(p.Text)))
            .Append((null, Ui.Hex("#484a2c"), Ui.FolderYellow))   // Reset = the game's own yellow folder tile
            .ToList();
        Height(ui, RowHeight);
        for (int i = 0; i < swatches.Count; i += 3)
        {
            ui.HorizontalLayout(4f, 0f);
            foreach (var (name, tile, text) in swatches.Skip(i).Take(3))
            {
                ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
                string mark = name == chosen ? "✓ " : "";
                var swatch = ui.Button((LocaleString)(mark + (name ?? "Reset")));
                Ui.UseBaseColor(swatch, tile);
                swatch.Label.Color.Value = text;
                swatch.LocalPressed += (_, _) => Guard.Run("choosing a folder colour", () => Places.SetFolderColor(place, name));
            }
            ui.NestOut();
        }
    }

    // ---- building blocks -----------------------------------------------------------------------------------------

    private static void Height(UIBuilder ui, float height)
    {
        ui.Style.MinHeight = height;
        ui.Style.PreferredHeight = height;
        ui.Style.FlexibleHeight = -1f;
    }

    private static void Header(UIBuilder ui, Uri icon, colorX tint, string title)
    {
        ui.HorizontalLayout(4f, 0f).ForceExpandWidth.Value = false;
        Ui.Fixed(ui, 24f);
        ui.Image(icon, tint).PreserveAspect.Value = true;
        Ui.Flexible(ui);
        ui.Text((LocaleString)$"<b>{title}</b>", bestFit: true, Alignment.MiddleLeft).Color.Value = tint;
        ui.NestOut();
        Ui.Flexible(ui);
    }

    private static void Hint(UIBuilder ui, string text)
    {
        Height(ui, RowHeight * 1.4f);
        ui.Text((LocaleString)$"<i>{text}</i>", bestFit: true, Alignment.MiddleLeft).Color.Value = Ui.DimText;
        Height(ui, RowHeight);
    }

    // "Label   value" on one line: a fixed-width grey label column and the value beside it. (Resonite's text has no
    // tab stops; the <pos> tag isn't supported and shows up literally.)
    private static void Line(UIBuilder ui, string label, string value)
    {
        ui.HorizontalLayout(6f, 0f).ForceExpandWidth.Value = false;
        Ui.Fixed(ui, 92f);
        var name = ui.Text((LocaleString)label, bestFit: true, Alignment.MiddleLeft);
        name.Color.Value = Ui.DimText;
        name.AutoSizeMax.Value = TextSize;
        Ui.Flexible(ui);
        var text = ui.Text((LocaleString)value, bestFit: true, Alignment.MiddleLeft);
        text.Color.Value = Ui.TextColor;
        text.AutoSizeMax.Value = TextSize;
        ui.NestOut();
        Ui.Flexible(ui);
    }
}
