using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace WorldsTabOverhaul;

// Moves the Worlds tab's search bar and page buttons from above the world list to below it (or back, when the
// search_bar_at_bottom setting is off). Unlike the rest of the mod this is a real layout change: it's the same as
// rearranging the panels yourself in dash edit mode, so the dash remembers it. Only the engine's default arrangement
// (search row directly on one side of the list) is touched; a layout you've rearranged yourself is left alone.
internal static class GridLayoutTweaks
{
    public static void Apply(GridContainer grid, int attempt = 0)
    {
        if (!grid.IsReady || !grid.HasLastCalculatedData)
        {
            // The dash lays its panels out a little after loading; try again for up to ~10 seconds.
            if (attempt < 20) grid.RunInUpdates(30, () => Guard.Run("moving the search bar", () => Apply(grid, attempt + 1)));
            return;
        }
        var facetsRoot = grid.FacetsRoot.Target;
        if (facetsRoot == null) return;
        var list = Find(grid, facetsRoot.GetComponentInChildren<WorldListFacetPreset>()?.Facet);
        var search = Find(grid, facetsRoot.GetComponentInChildren<SearchBarFacetPreset>()?.Facet);
        var paging = Find(grid, facetsRoot.GetComponentInChildren<PagingControlFacetPreset>()?.Facet);
        if (list == null || search == null || paging == null) return;

        var L = list.Value.Rect;
        var S = search.Value.Rect;
        var P = paging.Value.Rect;
        if (S.y != P.y || S.height != P.height) return;   // not one search row

        // IntRect Y grows upwards (it's computed from the canvas offsets).
        bool wantBottom = WorldsTabOverhaul.Get(WorldsTabOverhaul.SearchBarAtBottom);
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
        else return;

        Move(grid, list.Value, new IntRect(L.x, listY, L.width, L.height));
        Move(grid, search.Value, new IntRect(S.x, rowY, S.width, S.height));
        Move(grid, paging.Value, new IntRect(P.x, rowY, P.width, P.height));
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
