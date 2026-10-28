using System;
using System.Collections.Generic;
using System.Linq;
using FrooxEngine;

namespace SettingsTabOverhaul;

// The Advanced Settings button works as a folder: clicking it shows or hides the real category buttons under it
// instead of opening a page. Collapsed when the game starts.
//
// The real buttons are always built; collapsing just deactivates their slots, so the screen's own layout closes the
// gap and nothing has to be rebuilt. Each button's slot comes from the view's CategoryManager (`_items`), which is how
// the RootCategoryView keeps track of the buttons it made.
internal static class AdvancedFolder
{
    public static bool Expanded { get; private set; }

    // Views we've hidden buttons in, so they can all be shown again if the mod switches itself off.
    private static readonly List<WeakReference<RootCategoryView>> Views = [];

    // True if this navigation was a click on the Advanced button, which then toggles the folder instead.
    public static bool TryToggle(IDataFeedView? view, IReadOnlyList<string> path)
    {
        if (view is not RootCategoryView root || root.Feed.Target is not SettingsDataFeed) return false;
        if (path.Count != 1 || path[0] != Layout.AdvancedKey) return false;
        Expanded = !Expanded;
        Apply(root);
        RefreshLabel(root);
        // The buttons just shown get their hover information now (see CategoryHover).
        CategoryHover.Apply(root);
        return true;
    }

    // Shows or hides the real category buttons of a Settings view to match the folder. Called whenever the view adds
    // or updates a button, so rebuilt buttons follow the folder too.
    public static void Apply(RootCategoryView view)
    {
        Track(view);
        foreach (var data in view.CategoryManager._items.Values)
            if (IsFolded(data.item) && data.root != null && !data.root.IsDestroyed && data.root.ActiveSelf != Expanded)
                data.root.ActiveSelf = Expanded;
    }

    public static void ShowEverything()
    {
        foreach (var weak in Views)
            if (weak.TryGetTarget(out var view) && !view.IsDestroyed)
                view.RunSynchronously(() =>
                {
                    foreach (var data in view.CategoryManager._items.Values)
                        if (data.root != null && !data.root.IsDestroyed) data.root.ActiveSelf = true;
                });
        Views.Clear();
    }

    // The real categories: every root button except our two.
    private static bool IsFolded(DataFeedItem? item) => item is DataFeedCategory && item.IsRootItem && !Layout.IsOurs(item.ItemKey);

    // The ▸ / ▾ in front of "Advanced Settings": hand the view a fresh copy of the button's item.
    private static void RefreshLabel(RootCategoryView view)
    {
        var current = view.CategoryManager._items.Values.FirstOrDefault(d => d.item?.ItemKey == Layout.AdvancedKey).item;
        if (current == null) return;
        view.CategoryManager.UpdateItem(SettingsFeed.AdvancedCategory(current.Path ?? []));
    }

    private static void Track(RootCategoryView view)
    {
        Views.RemoveAll(w => !w.TryGetTarget(out var v) || v.IsDestroyed);
        if (!Views.Any(w => w.TryGetTarget(out var v) && v == view)) Views.Add(new WeakReference<RootCategoryView>(view));
    }
}
