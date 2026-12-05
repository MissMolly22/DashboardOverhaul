using System.Linq;
using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using InventoryTabOverhaul.Storage;

namespace InventoryTabOverhaul.UI;

// The path above the folder view, restyled as a breadcrumb so it no longer looks like more folder tiles:
//
//   [home] Inventory  ›  Avatars  ›  Cute                                                    [☆ Pin folder]
//
// A dark strip, earlier folders as light-blue links, the current folder highlighted, chevrons between them, and a pin
// toggle at the right end. Clicking an earlier folder goes back up to it, the same as the game's path buttons.
internal static class PathBar
{
    private const string BarName = "InventoryTabOverhaul Path";

    public static void Build(InventoryBrowser browser, List<string>? chain)
    {
        var root = browser._pathRoot.Target;
        root.DestroyChildren();
        if (chain == null) return;   // the group inventory list has no path

        var ui = new UIBuilder(root);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Panel(Ui.PathBackground).Slot.Name = BarName;
        var row = ui.HorizontalLayout(2f, 6f, Alignment.MiddleLeft);
        row.ForceExpandWidth.Value = false;
        row.PaddingTop.Value = 6f;
        row.PaddingBottom.Value = 6f;

        if (BrowserPatches.SearchOf(browser) is { ShowingResults: true } search)
        {
            ResultsBar(ui, search);
            return;
        }

        // The folders along the path, so each segment can take dropped items (moving them up) in edit mode.
        var folders = browser.CurrentDirectory?.GetChainFromRoot();
        bool editing = BrowserPatches.IsEditing(browser);
        for (int i = 0; i < chain.Count; i++)
        {
            int levels = chain.Count - 1 - i;
            if (i > 0) Chevron(ui);
            var segment = Segment(ui, chain[i], levels, isRoot: i == 0, () => browser.GoUp(levels));
            if (levels > 0 && folders != null && folders.Count == chain.Count) Dragging.RegisterTarget(segment, folders[i]);
        }

        Ui.Flexible(ui);
        int ticked = editing ? Dragging.TickedOf(browser).Count : 0;
        if (FolderMover.PendingOf(browser) is { } asking) AskMove(ui, browser, asking);
        else if (Notice.Of(browser) is { } notice)
        {
            // A message about the last thing you did ("Can't move that there: …"), for a few seconds; ✕ closes it.
            var text = ui.Text((LocaleString)$"<b>⚠ {notice.Text}</b>", bestFit: true, Alignment.MiddleCenter);
            text.Color.Value = notice.Color == colorX.Red ? Ui.Hex("#ff8080") : Ui.Hex("#ffc58a");
            text.AutoSizeMax.Value = 20f;
            Ui.Fixed(ui, 44f);
            ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
            var close = ui.Button((LocaleString)"✕");
            Ui.UseBaseColor(close, Ui.PathSegment);
            close.LocalPressed += (_, _) => Guard.Run("closing a message", () => Notice.Clear(browser));
        }
        else if (FolderMover.StatusOf(browser) is { } moving)
        {
            // A folder move is running: say how far it got (redrawn about twice a second, see BrowserPatches).
            var status = ui.Text((LocaleString)$"<b>{moving}</b>", bestFit: true, Alignment.MiddleCenter);
            status.Color.Value = Ui.Hex("#9cf2ac");
            status.AutoSizeMax.Value = 20f;
        }
        else if (editing && ticked == 0)
        {
            string reorder = Places.Sort == SortMode.Custom
                ? " Drop on the left or right side of a tile to put things before or after it."
                : " (Choose Sort: Custom to arrange things in your own order.)";
            var hint = ui.Text((LocaleString)("<i>Drag items or folders onto a folder (here, in this path, or in the sidebar) to move them. Tick several to move or delete them together." + reorder + "</i>"),
                bestFit: true, Alignment.MiddleCenter);
            hint.Color.Value = Ui.Hex("#ffc58a");
            hint.AutoSizeMax.Value = 20f;
            SelectAll(ui, browser);
        }
        else if (editing) SelectionControls(ui, browser, ticked);
        else ui.Empty("Spacer");

        bool results = BrowserPatches.SearchOf(browser) is { ShowingResults: true };
        if (editing || results || browser.CurrentDirectory is { CanWrite: true } here && here.OwnerId != "NONE") EditToggle(ui, browser, editing);
        var place = BrowserPatches.PlaceOf(browser.CurrentDirectory);
        if (place != null) PinToggle(ui, place);
    }

    // While things are ticked:   N selected   [Clear]   [Select all]   [Delete N]   (no Delete in search results)
    // Delete needs a second click within 3 seconds, like the game's own Delete button. Ticked folders are deleted with
    // everything in them (the game's own folder delete), and the confirm text says so.
    private static double _deleteArmedUntil;

    private static void SelectionControls(UIBuilder ui, InventoryBrowser browser, int count)
    {
        var label = ui.Text((LocaleString)$"<b>{count} selected</b>", bestFit: true, Alignment.MiddleRight);
        label.Color.Value = Ui.Hex("#9cf2ac");
        label.AutoSizeMax.Value = 22f;

        Ui.Fixed(ui, 90f);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var clear = ui.Button((LocaleString)"Clear");
        Ui.UseBaseColor(clear, Ui.PathSegment);
        clear.LocalPressed += (_, _) => Guard.Run("clearing ticks", () => Dragging.ClearTicks(browser));
        if (!Dragging.AllTicked(browser)) SelectAll(ui, browser);

        // Search results only list things that live in other folders: delete them from their own folder.
        if (BrowserPatches.SearchOf(browser) is { ShowingResults: true }) return;

        bool hasFolders = Dragging.TickedOf(browser).Any(e => e is RecordDirectory);
        bool armed = browser.Time.WorldTime < _deleteArmedUntil;
        string text = !armed ? $"Delete {count}" : hasFolders ? $"Click again: delete {count} + folder contents" : $"Click again to delete {count}";
        Ui.Fixed(ui, armed ? (hasFolders ? 360f : 250f) : 150f);
        var delete = ui.Button(OfficialAssets.Graphics.Icons.Inspector.Destroy, (LocaleString)text);
        Ui.UseBaseColor(delete, armed ? Ui.Hex("#8a2b38") : Ui.Hex("#4a2a33"));
        delete.LocalPressed += (_, _) => Guard.Run("deleting ticked items", () =>
        {
            if (browser.Time.WorldTime < _deleteArmedUntil && browser.CurrentDirectory is { } from)
            {
                _deleteArmedUntil = 0;
                var entries = Dragging.TickedHere(browser);
                Dragging.TickedOf(browser).Clear();
                Mover.DeleteEntries(browser, entries, from);
                return;
            }
            _deleteArmedUntil = browser.Time.WorldTime + 3.0;
            BrowserPatches.RedrawPathBar(browser);
            browser.RunInSeconds(3.1f, () => Guard.Run("disarming delete", () => BrowserPatches.RedrawPathBar(browser)));
        });
    }

    // "Select all": ticks every item and folder showing in the open folder (or in the search results).
    private static void SelectAll(UIBuilder ui, InventoryBrowser browser)
    {
        Ui.Fixed(ui, 120f);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var all = ui.Button((LocaleString)"Select all");
        Ui.UseBaseColor(all, Ui.PathSegment);
        all.LocalPressed += (_, _) => Guard.Run("selecting everything", () => Dragging.TickAll(browser));
    }

    // Before moving or renaming folders with more than FolderMover.AskOver items in them (nothing changes until Confirm):
    //   ⚠ Moving the folder Avatars (312 items) uploads every item again. Keep Resonite open until All Synced.  [Confirm] [Cancel]
    private static void AskMove(UIBuilder ui, InventoryBrowser browser, FolderMover.PendingMove pending)
    {
        string what = pending.Folders.Count == 1 ? $"the folder {Sorter.RawName(pending.Folders[0].Name)}" : $"{pending.Folders.Count} folders";
        string action = pending.IsRename ? $"Renaming {what} to {Sorter.RawName(pending.NewName)}" : $"Moving {what} to {Sorter.RawName(pending.To.Name)}";
        var text = ui.Text((LocaleString)$"<b>⚠ {action} moves {pending.Items} items, and they all sync again. Keep Resonite open until it says All Synced.</b>",
            bestFit: true, Alignment.MiddleRight);
        text.Color.Value = Ui.Hex("#ffc58a");
        text.AutoSizeMax.Value = 22f;

        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        Ui.Fixed(ui, 120f);
        var go = ui.Button((LocaleString)"Confirm");
        Ui.UseBaseColor(go, Ui.Hex("#5c4024"));
        go.Label.Color.Value = Ui.Hex("#ffc58a");
        go.LocalPressed += (_, _) => Guard.Run("moving a folder", () => FolderMover.Confirm(browser));
        Ui.Fixed(ui, 110f);
        var cancel = ui.Button((LocaleString)"Cancel");
        Ui.UseBaseColor(cancel, Ui.PathSegment);
        cancel.LocalPressed += (_, _) => Guard.Run("cancelling a move", () => FolderMover.Cancel(browser));
    }

    // "✎ Edit inventory": turns on drag-to-move (see Dragging). Orange while on.
    private static void EditToggle(UIBuilder ui, InventoryBrowser browser, bool editing)
    {
        Ui.Fixed(ui, 200f);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var button = ui.Button(OfficialAssets.Graphics.Icons.General.EditText, (LocaleString)(editing ? "Editing: On" : "Edit inventory"));
        Ui.UseBaseColor(button, editing ? Ui.Hex("#5c4024") : Ui.PathSegment);
        if (Ui.IconOf(button) is { } icon) icon.Tint.Value = editing ? Ui.Hex("#ffc58a") : Ui.DimText;
        button.Label.Color.Value = editing ? Ui.Hex("#ffc58a") : Ui.TextColor;
        button.LocalPressed += (_, _) => Guard.Run("the edit toggle", () => BrowserPatches.SetEditing(browser, !editing));
    }

    // While search results are showing:   🔍 Results for "cat" everywhere in Inventory · 12 found      [✕ Close search]
    private static void ResultsBar(UIBuilder ui, Search search)
    {
        Ui.Fixed(ui, 30f);
        ui.Image(OfficialAssets.Graphics.Icons.Dash.MagnifyingGlass, Ui.LinkText).PreserveAspect.Value = true;
        string where = search.ReturnDir is { } from
            ? search.Scope == Scope.Everywhere ? $"everywhere in {from.GetRootDirectory().Name}" : $"in {from.Name} and its subfolders"
            : "";
        string what = search.Query.Trim().Length > 0 ? $"\"{search.Query.Trim()}\" " : "";
        Ui.Flexible(ui);
        var text = ui.Text((LocaleString)$"Results for {what}{where}  <color=#7d8494>· {search.Status}</color>", bestFit: true, Alignment.MiddleLeft);
        text.Color.Value = colorX.White;
        text.AutoSizeMax.Value = 26f;

        Ui.Fixed(ui, 190f);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var close = ui.Button((LocaleString)"✕  Close search");
        Ui.UseBaseColor(close, Ui.Hex("#4a2a33"));
        close.LocalPressed += (_, _) => Guard.Run("closing the search", search.Close);
    }

    private static void Chevron(UIBuilder ui)
    {
        Ui.Fixed(ui, 22f);
        var chevron = ui.Text((LocaleString)"›", bestFit: true, Alignment.MiddleCenter);
        chevron.Color.Value = Ui.DimText;
    }

    private static Slot Segment(UIBuilder ui, string name, int levels, bool isRoot, System.Action goUp)
    {
        bool current = levels == 0;
        if (isRoot) Ui.Fixed(ui, 160f);
        else
        {
            ui.Style.MinWidth = -1f;
            ui.Style.PreferredWidth = -1f;
            ui.Style.FlexibleWidth = -1f;
        }
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        var button = isRoot ? ui.Button(OfficialAssets.Common.Icons.Home, (LocaleString)name) : ui.Button((LocaleString)name);
        // Names keep their rich text (coloured folder names), like the folder tiles do.
        button.Label.Color.Value = current ? colorX.White : Ui.LinkText;
        if (current) button.Label.Content.Value = "<b>" + name + "</b>";
        button.Label.HorizontalAutoSize.Value = true;
        Ui.UseBaseColor(button, current ? Ui.PathCurrent : Ui.PathSegment);
        if (isRoot && Ui.IconOf(button) is { } icon)
        {
            // Icon + text can't hug its content (that layout would stack the two on top of each other), so the root
            // gets a fixed width with a small square icon at the left.
            icon.Tint.Value = current ? colorX.White : Ui.LinkText;
            icon.PreserveAspect.Value = true;
            icon.RectTransform.AnchorMax.Value = new float2(0f, 1f);
            icon.RectTransform.OffsetMin.Value = new float2(8f, 6f);
            icon.RectTransform.OffsetMax.Value = new float2(32f, -6f);
            button.Label.RectTransform.AnchorMin.Value = float2.Zero;
            button.Label.RectTransform.OffsetMin.Value = new float2(38f, 0f);
        }
        else Ui.HugContent(button.Slot, 12f);
        if (!current) button.LocalPressed += (_, _) => Guard.Run("the path bar", goUp);
        return button.Slot;
    }

    private static void PinToggle(UIBuilder ui, Place place)
    {
        bool pinned = Places.IsPinned(place);
        Ui.Fixed(ui, 170f);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var button = ui.Button(OfficialAssets.Common.Icons.Star, (LocaleString)(pinned ? "Pinned" : "Pin folder"));
        Ui.UseBaseColor(button, pinned ? Ui.Hex("#4a4220") : Ui.PathSegment);
        if (Ui.IconOf(button) is { } icon) icon.Tint.Value = pinned ? Ui.PinYellow : Ui.DimText;
        button.Label.Color.Value = pinned ? Ui.PinYellow : Ui.TextColor;
        // Places.Changed rebuilds the bar, which redraws this button in its new state.
        button.LocalPressed += (_, _) => Guard.Run("the pin button", () => Places.TogglePin(place));
    }
}
