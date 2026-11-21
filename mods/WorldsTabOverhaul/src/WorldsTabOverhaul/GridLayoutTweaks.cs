using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace WorldsTabOverhaul;

// Moves the Worlds tab's search bar and page buttons from above the world list to below it (or back, when the
// search_bar_at_bottom setting is off). Unlike the rest of the mod this is a real layout change: it's the same as
// rearranging the panels yourself in dash edit mode, and the dash is saved to the cloud. So it never reaches the save:
// SaveHook puts the search bar back above the list for the moment each save is taken and moves it down again right
// after, and the saved dash always has the game's own layout. Only the engine's default arrangement (search row
// directly on one side of the list) is touched; a layout you've rearranged yourself is left alone.
internal static class GridLayoutTweaks
{
    // The grids whose search bar this session moved below the list.
    private static readonly HashSet<GridContainer> MovedDown = [];

    // Returns false while the Worlds screen hasn't laid out its panels yet (that only happens the first time the tab is
    // opened, which can be minutes after the dash loads), so the caller tries again later; true once it's handled.
    public static bool Apply(GridContainer grid, bool wantBottom)
    {
        if (!TryMove(grid, wantBottom, out var moved)) return false;
        if (moved)
        {
            if (wantBottom) MovedDown.Add(grid);
            else MovedDown.Remove(grid);
        }
        return true;
    }

    // ---- Keeping it out of the saved dash (SaveHook) ----------------------------------------------------------------

    // Puts the search bar back above the list in every grid under `saved` that this session moved down. Returns those
    // grids, for RestoreAfterSave.
    public static List<GridContainer> PutBackForSave(Slot saved)
    {
        var putBack = new List<GridContainer>();
        MovedDown.RemoveWhere(g => g.IsRemoved);
        foreach (var grid in MovedDown)
            if (grid.Slot.IsChildOf(saved, includeSelf: true) && TryMove(grid, wantBottom: false, out var moved) && moved)
                putBack.Add(grid);
        return putBack;
    }

    public static void RestoreAfterSave(List<GridContainer> grids)
    {
        foreach (var grid in grids)
            if (!grid.IsRemoved) TryMove(grid, wantBottom: true, out _);
    }

    // ---- Moving ------------------------------------------------------------------------------------------------

    // False while the panels aren't laid out; otherwise true, with `moved` saying whether anything changed.
    private static bool TryMove(GridContainer grid, bool wantBottom, out bool moved)
    {
        moved = false;
        if (!grid.IsReady || !grid.HasLastCalculatedData) return false;
        var facetsRoot = grid.FacetsRoot.Target;
        if (facetsRoot == null) return true;
        var list = Find(grid, facetsRoot.GetComponentInChildren<WorldListFacetPreset>()?.Facet);
        var search = Find(grid, facetsRoot.GetComponentInChildren<SearchBarFacetPreset>()?.Facet);
        var paging = Find(grid, facetsRoot.GetComponentInChildren<PagingControlFacetPreset>()?.Facet);
        if (list == null || search == null || paging == null) return false;   // panels not placed yet

        var L = list.Value.Rect;
        var S = search.Value.Rect;
        var P = paging.Value.Rect;
        if (S.y != P.y || S.height != P.height) return true;   // not one search row

        // IntRect Y grows upwards (it's computed from the canvas offsets).
        bool isAbove = S.y == L.y + L.height;
        bool isBelow = S.y + S.height == L.y;
        int rowY, listY;
        if (wantBottom && isAbove)
        {
            rowY = L.y;
            listY = L.y + S.height;
        }
        else if (!wantBottom && isBelow)
        {
            listY = S.y;
            rowY = S.y + L.height;
        }
        else return true;

        Move(grid, list.Value, new IntRect(L.x, listY, L.width, L.height));
        Move(grid, search.Value, new IntRect(S.x, rowY, S.width, S.height));
        Move(grid, paging.Value, new IntRect(P.x, rowY, P.width, P.height));
        moved = true;
        return true;
    }

    private readonly record struct Placed(NestedCanvas Canvas, Facet Facet, IntRect Rect);

    private static Placed? Find(GridContainer grid, Facet? facet)
    {
        if (facet == null) return null;
        var rects = new List<IntRect>();
        grid.GetCurrentRects(rects);
        int i = 0;
        foreach (var child in grid.ContentRoot.Slot.Children)
        {
            if (child.GetComponent<RectTransform>() == null) continue;
            var canvas = child.GetComponent<NestedCanvas>();
            if (canvas?.TargetCanvas.Target?.Slot.GetComponentInParents<Facet>() == facet) return new Placed(canvas, facet, rects[i]);
            i++;
        }
        return null;
    }

    private static void Move(GridContainer grid, Placed placed, IntRect rect)
    {
        placed.Canvas.RectTransform.SetFixedRect(grid.ToVisualRect(rect));
        placed.Facet.UpdatePlacedSize(grid, placed.Canvas);
    }
}
