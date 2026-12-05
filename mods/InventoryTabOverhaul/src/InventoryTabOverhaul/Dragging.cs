using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using InventoryTabOverhaul.Storage;
using InventoryTabOverhaul.UI;
using Record = FrooxEngine.Store.Record;

namespace InventoryTabOverhaul;

// Edit inventory mode: decorated tiles, ticking several items, and drag and drop.
//
// In edit mode every item tile gets an orange frame and a tick box in its top-left corner (green once ticked). Ticked
// items move together when any one of them is dragged, and the path bar offers "Delete N" for them.
//
// How dragging works: once a button is pressed, the canvas keeps sending that button the pointer's position
// (InteractionElement.TouchExitLock) even after the pointer leaves it, and Button passes that position on as
// ButtonEventData.localPoint in canvas units. So while an item tile is held, its LocalPressing event tells us where the
// pointer is, and Canvas.GetIntersectingTransformsIntern (the canvas's own hit test, which respects the scroll area's
// clipping) tells us what's under it. While dragging, the item's thumbnail follows the pointer and the folder under it
// lights up green; letting go there moves the item(s) (Mover).
//
// Drop targets: folder tiles in the open folder, folders in the path bar (to move up), and pinned/recent folders in
// the sidebar; a folder in a different inventory (a group's, when dragging from yours) lights up red and refuses.
// The path bar and sidebar register theirs here (RegisterTarget), keyed by slot, with the inventory they're in.
//
// Tiles normally hand a vertical or sideways drag to the scroll area (that's how drag-to-scroll works). In edit mode
// that hand-off is switched off, so dragging a tile drags the tile.
internal static class Dragging
{
    private const float StartDistance = 24f;   // canvas units the pointer must travel before a press becomes a drag
    private const float GhostSize = 72f;
    private const string DecorName = "InventoryTabOverhaul Edit Frame";

    private static readonly colorX EditOrange = colorX.FromHexCode("#ff9a3c");
    private static readonly colorX TickGreen = colorX.FromHexCode("#3fd46a");
    private static readonly colorX DropGreen = colorX.FromHexCode("#52ff8a");
    private static readonly colorX BlockedRed = colorX.FromHexCode("#ff5a5a");

    // A registered drop place: how to find its folder, and whose inventory it's in (to refuse cross-inventory drops early).
    private sealed record Target(Func<Task<RecordDirectory?>> Resolve, string OwnerId);

    private static readonly ConditionalWeakTable<Slot, Target> Targets = new();
    private static readonly ConditionalWeakTable<Button, object> Hooked = new();
    private static readonly Dictionary<InventoryBrowser, HashSet<object>> Ticked = new();

    private sealed class Drag
    {
        public InventoryItemUI Tile = null!;
        public List<object> Entries = [];   // the items (Record) and folders (RecordDirectory) being dragged
        public float2 Start;
        public bool Active;
        public Slot? Highlight;
        public Slot? TargetSlot;
        public Placement Placement;
        public Slot? Ghost;
        public bool Unmovable;              // something being dragged can't be moved anywhere (your own public folder)
        public bool? ShowingNo;             // whether the ghost shows the red "can't" sign
    }

    private static readonly Dictionary<InventoryBrowser, Drag> Current = new();

    public static void RegisterTarget(Slot slot, string ownerId, Func<Task<RecordDirectory?>> resolve) =>
        Targets.AddOrUpdate(slot, new Target(resolve, ownerId));

    public static void RegisterTarget(Slot slot, RecordDirectory directory) =>
        Targets.AddOrUpdate(slot, new Target(() => Task.FromResult<RecordDirectory?>(directory), directory.OwnerId));

    // ---- ticked items --------------------------------------------------------------------------------------------

    public static HashSet<object> TickedOf(InventoryBrowser browser)
    {
        if (!Ticked.TryGetValue(browser, out var set)) Ticked[browser] = set = new HashSet<object>();
        return set;
    }

    public static void ClearTicks(InventoryBrowser browser)
    {
        if (Ticked.TryGetValue(browser, out var set) && set.Count > 0)
        {
            set.Clear();
            Decorate(browser, BrowserPatches.IsEditing(browser));
            BrowserPatches.RedrawPathBar(browser);
        }
    }

    // The items and folders whose tiles are showing (a "This folder" search hides the ones that don't match).
    private static List<object> Showing(InventoryBrowser browser) =>
        Tiles(browser).Where(t => t.Slot.IsActive).Select(t => EntryOf(t.Tile)).OfType<object>().ToList();

    public static bool AllTicked(InventoryBrowser browser)
    {
        var showing = Showing(browser);
        return showing.Count > 0 && showing.All(TickedOf(browser).Contains);
    }

    // Select all: ticks every tile that's showing.
    public static void TickAll(InventoryBrowser browser)
    {
        TickedOf(browser).UnionWith(Showing(browser));
        Decorate(browser, true);
        BrowserPatches.RedrawPathBar(browser);
    }

    private static void ToggleTick(InventoryBrowser browser, object entry)
    {
        var set = TickedOf(browser);
        if (!set.Remove(entry)) set.Add(entry);
        Decorate(browser, true);
        BrowserPatches.RedrawPathBar(browser);   // "N selected" and Delete N
    }

    // ---- tiles ---------------------------------------------------------------------------------------------------

    // Prepares the open folder's tiles: hooks the drag events once per tile, switches drag-to-scroll off while
    // editing, and adds or removes the edit frames.
    public static void PrepareTiles(InventoryBrowser browser, bool editing)
    {
        foreach (var (slot, tile, button) in Tiles(browser))
        {
            if (button.PassThroughVerticalMovement.Value == editing) button.PassThroughVerticalMovement.Value = !editing;
            if (button.PassThroughHorizontalMovement.Value == editing) button.PassThroughHorizontalMovement.Value = !editing;
            if (Hooked.TryGetValue(button, out _)) continue;
            Hooked.Add(button, new object());
            button.LocalPressing += (b, data) => Guard.Run("dragging an item", () => OnPressing(browser, tile, b, data));
            button.LocalReleased += (b, data) => Guard.Run("dropping an item", () => OnReleased(browser, tile));
        }
        Decorate(browser, editing);
    }

    private static IEnumerable<(Slot Slot, InventoryItemUI Tile, Button Button)> Tiles(InventoryBrowser browser)
    {
        foreach (var grid in new[] { browser._folderGrid.Target, browser._itemGrid.Target })
        {
            if (grid == null || grid.IsRemoved) continue;
            foreach (var slot in grid.Slot.Children.ToList())
                if (slot.GetComponent<InventoryItemUI>() is { } tile && slot.GetComponent<Button>() is { } button)
                    yield return (slot, tile, button);
        }
    }

    // Orange frame + tick box on every item tile while editing (green when ticked); nothing otherwise.
    private static void Decorate(InventoryBrowser browser, bool editing)
    {
        var ticked = TickedOf(browser);
        foreach (var (slot, tile, _) in Tiles(browser))
        {
            var decor = slot.FindChild(DecorName);
            var entry = EntryOf(tile);
            bool wanted = editing && entry != null;
            if (!wanted)
            {
                decor?.Destroy();
                continue;
            }
            bool isTicked = ticked.Contains(entry!);
            if (decor == null) decor = BuildDecor(browser, slot, entry!);
            foreach (var edge in decor.GetComponentsInChildren<Image>(i => i.Slot.Tag == "edge"))
                if (edge.Tint.Value != (isTicked ? TickGreen : EditOrange)) edge.Tint.Value = isTicked ? TickGreen : EditOrange;
            if (decor.FindChild("Tick")?.GetComponent<Button>() is { } box)
            {
                var color = isTicked ? TickGreen : colorX.FromHexCode("#1b1e25");
                if (box.BaseColor.Value != color) box.BaseColor.Value = color;
                Ui.SetActive(box.Slot.FindChild("Check"), isTicked);
            }
        }
    }

    private static Slot BuildDecor(InventoryBrowser browser, Slot tile, object entry)
    {
        var decor = Box(tile, DecorName, float2.Zero, float2.One);
        decor.Slot.PersistentSelf = false;
        decor.Slot.AttachComponent<IgnoreLayout>();
        Frame(decor.Slot, EditOrange, 3f, "edge");

        var ui = new UIBuilder(decor.Slot);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var box = ui.Button((LocaleString)"");
        box.Slot.Name = "Tick";
        box.RectTransform.AnchorMin.Value = new float2(0f, 1f);
        box.RectTransform.AnchorMax.Value = new float2(0f, 1f);
        box.RectTransform.OffsetMin.Value = new float2(5f, -31f);
        box.RectTransform.OffsetMax.Value = new float2(31f, -5f);
        Ui.UseBaseColor(box, colorX.FromHexCode("#1b1e25"));
        // The tick is an icon, not text: the game recolours a tile's "label" (the first Text inside it) when you
        // select it, and on picture tiles that would be our tick, turned invisible.
        box.Label?.Slot.Destroy();
        var check = Ui.Overlay(box.Slot, "Check", new float2(0.1f, 0.1f), new float2(0.9f, 0.9f), OfficialAssets.Common.Icons.Check, colorX.White);
        check.Slot.ActiveSelf = false;
        Frame(box.Slot, EditOrange, 2f, null);
        box.LocalPressed += (_, _) => Guard.Run("ticking an item", () => ToggleTick(browser, entry));
        return decor.Slot;
    }

    // ---- dragging ------------------------------------------------------------------------------------------------

    // Whose inventory a dragged item or folder is in.
    private static string? OwnerOf(object entry) => entry switch
    {
        Record record => record.OwnerId,
        RecordDirectory folder => folder.EntryRecord?.OwnerId ?? folder.OwnerId,
        _ => null,
    };

    // What a tile stands for: its item (Record) or its folder (RecordDirectory, including shared links).
    private static object? EntryOf(InventoryItemUI tile) => (object?)tile.Item ?? tile.Directory;

    // Ticked entries that are still in the open folder.
    public static List<object> TickedHere(InventoryBrowser browser)
    {
        var here = browser.CurrentDirectory;
        if (here == null) return [];
        return TickedOf(browser).Where(e => e is Record r ? here.Records.Contains(r) : e is RecordDirectory d && here.Subdirectories.Contains(d)).ToList();
    }

    private static void OnPressing(InventoryBrowser browser, InventoryItemUI tile, IButton button, ButtonEventData data)
    {
        if (!BrowserPatches.IsEditing(browser) || EntryOf(tile) is not { } entry) return;
        if (!Current.TryGetValue(browser, out var drag) || drag.Tile != tile)
        {
            Clear(browser);
            Current[browser] = drag = new Drag { Tile = tile, Start = data.localPoint };
        }
        var canvas = ((Button)button).RectTransform.Canvas;
        if (!drag.Active)
        {
            if (MathX.Distance(drag.Start, data.localPoint) < StartDistance) return;
            drag.Active = true;
            // Dragging a ticked tile takes everything ticked along; an unticked one goes alone.
            drag.Entries = TickedOf(browser).Contains(entry) ? TickedHere(browser) : [entry];
            drag.Ghost = BuildGhost(browser, tile, drag.Entries.Count);
            drag.Unmovable = drag.Entries.Any(e => e is RecordDirectory folder && FolderMover.IsPublic(folder));
        }

        MoveGhost(browser, drag.Ghost, data.localPoint);
        // Search results aren't a real folder, so there's no order to arrange there.
        bool canReorder = BrowserPatches.SearchOf(browser) is not { ShowingResults: true };
        var (target, placement) = FindTarget(canvas, data.localPoint, drag.Entries, canReorder);
        if (target == drag.TargetSlot && placement == drag.Placement && drag.ShowingNo != null) return;
        // Like a file explorer: a red "no" sign on the dragged thumbnail wherever letting go wouldn't move it.
        bool cantDrop = target != null && placement == Placement.Into && CantDropInto(browser, drag.Entries, target);
        bool no = drag.Unmovable || placement == Placement.Blocked || cantDrop;
        if (drag.ShowingNo != no) ShowNo(drag.Ghost, no);
        drag.ShowingNo = no;
        drag.Highlight?.Destroy();
        drag.Highlight = target == null ? null
            : placement == Placement.Into ? Highlight(target, no ? BlockedRed : DropGreen)
            : placement == Placement.Blocked ? Highlight(target, BlockedRed)
            : InsertionBar(target, placement == Placement.After);
        drag.TargetSlot = target;
        drag.Placement = placement;
    }

    // A folder tile under the pointer that none of the dragged things could go into (already there, a folder into
    // itself, …). Sidebar and path bar folders are only known once they're loaded, so they're checked when dropped.
    private static bool CantDropInto(InventoryBrowser browser, List<object> entries, Slot target)
    {
        if (target.GetComponent<InventoryItemUI>() is not { Directory: { } to }) return false;
        var search = BrowserPatches.SearchOf(browser) is { ShowingResults: true } results ? results : null;
        return entries.All(entry => entry switch
        {
            Record record => Mover.WhyNot(record, search != null ? search.SourceOf(record) : browser.CurrentDirectory, to) != null,
            RecordDirectory folder => FolderMover.WhyNot(folder, to, folder.Name) != null,
            _ => true,
        });
    }

    private static void OnReleased(InventoryBrowser browser, InventoryItemUI tile)
    {
        if (!Current.TryGetValue(browser, out var drag) || drag.Tile != tile) return;
        var target = drag.Active ? drag.TargetSlot : null;
        var placement = drag.Placement;
        var entries = drag.Entries;
        Clear(browser);
        var from = browser.CurrentDirectory;
        if (target == null || from == null || entries.Count == 0) return;

        if (placement == Placement.Blocked)
        {
            // Within one inventory a move only changes which folder a record says it's in. Between your inventory and
            // a group's it would mean copying everything into the other inventory and deleting the originals, which
            // this mod doesn't do.
            Notice.Show(browser, "Things can only be moved within the same inventory (yours, or one group's).", colorX.Orange);
            return;
        }
        if (placement != Placement.Into)
        {
            if (target.GetComponent<InventoryItemUI>() is { } beside && EntryOf(beside) is { } anchor)
                Sorter.Reorder(browser, entries, anchor, after: placement == Placement.After);
            return;
        }
        if (target.GetComponent<InventoryItemUI>() is { Directory: { } folder })
        {
            Drop(browser, entries, from, folder);
            return;
        }
        if (!Targets.TryGetValue(target, out var registered)) return;
        browser.StartTask(async () =>
        {
            var to = await registered.Resolve();
            Guard.Run("dropping", () => { if (to != null) Drop(browser, entries, from, to); });
        });
    }

    // Items move straight away (Mover); folders then move one after another (FolderMover).
    //
    // From search results, each item moves from the real folder it's in (the results view only lists it), and the
    // things being moved leave the results.
    private static void Drop(InventoryBrowser browser, List<object> entries, RecordDirectory from, RecordDirectory to)
    {
        var items = entries.OfType<Record>().ToList();
        var folders = entries.OfType<RecordDirectory>().ToList();
        if (BrowserPatches.SearchOf(browser) is { ShowingResults: true } search)
        {
            var leaving = new List<object>();
            foreach (var group in items.GroupBy(search.SourceOf))
            {
                if (group.Key is not { } source) continue;
                var movable = group.Where(r => Mover.WhyNot(r, source, to) == null).ToList();
                if (movable.Count == 0)
                {
                    Notice.Show(browser, $"Can't move that there: {Mover.WhyNot(group.First(), source, to)}.", colorX.Orange);
                    continue;
                }
                Mover.MoveItems(browser, movable, source, to);
                leaving.AddRange(movable);
            }
            // Folders leave the results only once their move really starts (a big one asks first, and can be cancelled).
            if (folders.Count > 0) FolderMover.AskMove(browser, folders, to, onStart: () => search.Forget(folders));
            TickedOf(browser).ExceptWith(entries);
            search.Forget(leaving);
            BrowserPatches.RedrawPathBar(browser);
            return;
        }
        if (items.Count > 0) Mover.MoveItems(browser, items, from, to);
        if (folders.Count > 0) FolderMover.AskMove(browser, folders, to);
        TickedOf(browser).ExceptWith(entries);
        BrowserPatches.RedrawPathBar(browser);
    }

    public static void Clear(InventoryBrowser browser)
    {
        if (!Current.TryGetValue(browser, out var drag)) return;
        if (drag.Highlight is { IsRemoved: false } highlight) highlight.Destroy();
        if (drag.Ghost is { IsRemoved: false } ghost) ghost.Destroy();
        Current.Remove(browser);
    }

    // Where a drop lands: into a folder, or (Custom sort) just before or after a tile.
    private enum Placement { Into, Before, After, Blocked }

    // What's under the pointer that the dragged things could be dropped on: a path bar or sidebar folder first (always
    // "into"), then a tile. With Sort: Custom, dropping on the left or right part of a tile of the same kind places the
    // dragged things before or after it (on a folder only its outer edges do that; its middle still means "into").
    // Shared/link folders and the folders being dragged are never moved into.
    private static (Slot? Slot, Placement Placement) FindTarget(Canvas canvas, float2 point, List<object> dragged, bool canReorder)
    {
        var rects = new List<RectTransform>();
        canvas.GetIntersectingTransformsIntern(point, rects);
        (Slot? Slot, Placement Placement) tileHit = (null, Placement.Into);
        foreach (var rect in rects)
        {
            for (var slot = rect.Slot; slot != null && slot != canvas.Slot; slot = slot.Parent)
            {
                if (Targets.TryGetValue(slot, out var place))
                    return (slot, dragged.All(e => OwnerOf(e) == place.OwnerId) ? Placement.Into : Placement.Blocked);
                if (tileHit.Slot == null && slot.GetComponent<InventoryItemUI>() is { } tile && TilePlacement(tile, point, dragged, canReorder) is { } placement)
                    tileHit = (slot, placement);
            }
        }
        return tileHit;
    }

    private static Placement? TilePlacement(InventoryItemUI tile, float2 point, List<object> dragged, bool canReorder)
    {
        if (EntryOf(tile) is not { } entry || dragged.Contains(entry)) return null;
        bool reorder = canReorder && Places.Sort == SortMode.Custom
                       && (tile.Item != null ? dragged.All(e => e is Record) : dragged.All(e => e is RecordDirectory));
        float x = tile.Slot.GetComponent<RectTransform>().ComputeGlobalComputeRect().GetNormalizedPoint(point).x;
        if (tile.Directory is { IsLink: false })
        {
            if (reorder && x < 0.22f) return Placement.Before;
            if (reorder && x > 0.78f) return Placement.After;
            return Placement.Into;
        }
        if (!reorder) return null;   // items and links can't be moved into
        return x < 0.5f ? Placement.Before : Placement.After;
    }

    // ---- visuals -------------------------------------------------------------------------------------------------

    // The drop target lights up: a translucent green wash and a thick bright green frame, drawn on top.
    private static Slot Highlight(Slot target, colorX color)
    {
        var rect = Box(target, "InventoryTabOverhaul Drop Target", float2.Zero, float2.One);
        rect.Slot.PersistentSelf = false;
        rect.Slot.AttachComponent<IgnoreLayout>();
        rect.Slot.AttachComponent<Image>().Tint.Value = color.SetA(0.28f);
        Frame(rect.Slot, color, 5f, null);
        return rect.Slot;
    }

    // Custom order: a bright orange bar on the left or right edge of the tile the dragged things will go beside,
    // reaching a little into the gap between tiles.
    private static Slot InsertionBar(Slot target, bool after)
    {
        float x = after ? 1f : 0f;
        var rect = Box(target, "InventoryTabOverhaul Insert Here", new float2(x, -0.05f), new float2(x, 1.05f));
        rect.OffsetMin.Value = new float2(-4f, 0f);
        rect.OffsetMax.Value = new float2(4f, 0f);
        rect.Slot.PersistentSelf = false;
        rect.Slot.AttachComponent<IgnoreLayout>();
        rect.Slot.AttachComponent<Image>().Tint.Value = EditOrange;
        return rect.Slot;
    }

    // The dragged item's thumbnail (with a count when several are moving), drawn above everything in the browser.
    private static Slot BuildGhost(InventoryBrowser browser, InventoryItemUI tile, int count)
    {
        var rect = Box(browser.Slot, "InventoryTabOverhaul Drag Ghost", float2.Zero, float2.Zero);
        rect.Slot.PersistentSelf = false;
        rect.Slot.OrderOffset = long.MaxValue / 2;   // last child = drawn on top
        rect.Slot.AttachComponent<IgnoreLayout>();
        var background = rect.Slot.AttachComponent<Image>();
        background.Tint.Value = colorX.FromHexCode("#1b1e25").SetA(0.85f);
        Frame(rect.Slot, EditOrange, 3f, null);

        var picture = Box(rect.Slot, "Thumbnail", float2.Zero, float2.One);
        picture.OffsetMin.Value = new float2(4f, 4f);
        picture.OffsetMax.Value = new float2(-4f, -4f);
        var image = picture.Slot.AttachComponent<Image>();
        image.PreserveAspect.Value = true;
        if (tile.Directory != null)
        {
            // A folder tile's own picture is part of its frame, so the ghost shows a folder icon instead.
            image.Sprite.Target = picture.Slot.AttachSprite(OfficialAssets.Common.Icons.Folder);
            image.Tint.Value = FolderMover.IsPublic(tile.Directory) || tile.Directory.IsLink ? colorX.FromHexCode("#5ee8ff") : colorX.White;
        }
        else if (Ui.IconOf(tile.Button) is { } icon && icon.Sprite.Target != null) image.Sprite.Target = icon.Sprite.Target;
        else image.Tint.Value = colorX.Clear;

        // The red "no" sign, shown while letting go wouldn't move anything (ShowNo).
        var no = Box(rect.Slot, NoName, new float2(0.3f, -0.15f), new float2(1.15f, 0.7f));
        var sign = no.Slot.AttachComponent<Text>();
        sign.Content.Value = "🚫";
        sign.Align = Alignment.MiddleCenter;
        sign.Color.Value = BlockedRed;
        sign.AutoSize = true;
        sign.AutoSizeMax.Value = 80f;
        no.Slot.ActiveSelf = false;

        if (count > 1)
        {
            var badge = Box(rect.Slot, "Count", new float2(0.55f, 0.7f), new float2(1.15f, 1.15f));
            badge.Slot.AttachComponent<Image>().Tint.Value = TickGreen;
            var text = Box(badge.Slot, "Text", float2.Zero, float2.One).Slot.AttachComponent<Text>();
            text.Content.Value = $"<b>{count}</b>";
            text.Align = Alignment.MiddleCenter;
            text.Color.Value = colorX.Black;
            text.AutoSize = true;
            text.AutoSizeMax.Value = 40f;
        }
        return rect.Slot;
    }

    private const string NoName = "Can't Move";

    private static void ShowNo(Slot? ghost, bool no)
    {
        if (ghost is not { IsRemoved: false }) return;
        if (ghost.FindChild(NoName) is { } sign) sign.ActiveSelf = no;
        foreach (var frame in ghost.Children.Where(c => c.Name != NoName && c.Name != "Thumbnail" && c.Name != "Count"))
            if (frame.GetComponent<Image>() is { } line) line.Tint.Value = no ? BlockedRed : EditOrange;
    }

    // Places the ghost just below and to the right of the pointer, so it doesn't hide what's being pointed at.
    private static void MoveGhost(InventoryBrowser browser, Slot? ghost, float2 point)
    {
        if (ghost is not { IsRemoved: false } || browser.Slot.GetComponent<RectTransform>() is not { } area) return;
        var bounds = area.ComputeGlobalComputeRect();
        var anchor = bounds.GetNormalizedPoint(point);
        var rect = ghost.GetComponent<RectTransform>();
        rect.AnchorMin.Value = anchor;
        rect.AnchorMax.Value = anchor;
        rect.OffsetMin.Value = new float2(14f, -14f - GhostSize);
        rect.OffsetMax.Value = new float2(14f + GhostSize, -14f);
    }

    private static RectTransform Box(Slot parent, string name, float2 min, float2 max)
    {
        var slot = parent.AddSlot(name);
        var rect = slot.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = min;
        rect.AnchorMax.Value = max;
        return rect;
    }

    // A rectangular outline: four thin images along the edges of `parent`.
    private static void Frame(Slot parent, colorX color, float thickness, string? tag)
    {
        void Edge(string name, float2 min, float2 max, float2 offsetMin, float2 offsetMax)
        {
            var rect = Box(parent, name, min, max);
            rect.OffsetMin.Value = offsetMin;
            rect.OffsetMax.Value = offsetMax;
            rect.Slot.AttachComponent<Image>().Tint.Value = color;
            if (tag != null) rect.Slot.Tag = tag;
        }
        Edge("Left", new float2(0f, 0f), new float2(0f, 1f), float2.Zero, new float2(thickness, 0f));
        Edge("Right", new float2(1f, 0f), new float2(1f, 1f), new float2(-thickness, 0f), float2.Zero);
        Edge("Bottom", new float2(0f, 0f), new float2(1f, 0f), float2.Zero, new float2(0f, thickness));
        Edge("Top", new float2(0f, 1f), new float2(1f, 1f), new float2(0f, -thickness), float2.Zero);
    }
}
