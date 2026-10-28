using System.Collections.Generic;
using FrooxEngine;
using Record = FrooxEngine.Store.Record;

namespace WorldsTabOverhaul;

// Feeds the favourite worlds into the world list. The list manager already has a path for showing a fixed list of
// records: "Local Worlds" (machine-saved worlds), which it loads once into _localWorlds and then merges with whatever
// else is shown. The Favorite Worlds button turns on only that source, and while it's active we hand the manager our
// list instead of its local-worlds lookup. Searching, sorting and paging then work exactly as for any other list.
internal static class FavoritesFeed
{
    private sealed class FavoriteList(IEnumerable<Record> records, int stamp) : List<Record>(records)
    {
        public readonly int Stamp = stamp;
    }

    private static readonly HashSet<LegacyWorldListManager> Managers = [];

    public static void Init() => Favorites.Changed += () => Guard.Run("refreshing the Favorite Worlds list", () =>
    {
        Managers.RemoveWhere(m => m.IsRemoved);
        foreach (var gone in new List<LegacyWorldListManager>(LastPage.Keys)) if (gone.IsRemoved) LastPage.Remove(gone);
        foreach (var manager in Managers) manager.MarkChangeDirty();   // re-runs BeforeOnChanges below
    });

    public static void BeforeOnChanges(LegacyWorldListManager __instance)
    {
        if (__instance.World != Userspace.UserspaceWorld) return;
        if (!ModState.Active)
        {
            if (!Guard.Disabled) Release(__instance);
            return;
        }
        Guard.Run("the Favorite Worlds list", () => Update(__instance));
        Guard.Run("scrolling the world list", () => ScrollToTopOnNewPage(__instance));
    }

    // Hands every world list back its own local-worlds list (when the mod is switched off or trips its guard).
    public static void ReleaseAll()
    {
        Managers.RemoveWhere(m => m.IsRemoved);
        foreach (var manager in Managers) Release(manager);
    }

    private static void Release(LegacyWorldListManager manager)
    {
        if (manager.IsRemoved || manager._localWorlds is not FavoriteList) return;
        manager._localWorlds = null!;
        manager._worldsDirty = true;
        manager._parametersChanged = true;
        manager.MarkChangeDirty();
    }

    // The engine keeps the scroll position when the page (or the search) changes, so a new page opens part-way down,
    // and the saved dash remembers where the list was scrolled, so the first open can start at the bottom. Both go to
    // the top: the first time we see a list, and whenever its page or search changes.
    private static readonly Dictionary<LegacyWorldListManager, (int Skip, string? Search)> LastPage = [];

    private static void ScrollToTopOnNewPage(LegacyWorldListManager manager)
    {
        var page = (manager.SkipItems.Value, manager.SearchTerm.Value);
        bool known = LastPage.TryGetValue(manager, out var last);
        LastPage[manager] = page;
        if (known && last == page) return;

        var scroll = manager.Slot.GetComponentInParents<FrooxEngine.UIX.ScrollRect>();
        if (scroll == null) return;
        scroll.MoveToTop();
        // Again once the new results have been laid out, in case the content height changed under us.
        manager.RunInUpdates(10, () => { if (!scroll.IsRemoved) scroll.MoveToTop(); });
        if (!known) TopWhenFirstShown(manager, scroll, 0);
    }

    // The dash loads with the Worlds tab closed; once it is first opened and filled, start at the top again.
    private static void TopWhenFirstShown(LegacyWorldListManager manager, FrooxEngine.UIX.ScrollRect scroll, int shownFor)
    {
        if (manager.IsRemoved || scroll.IsRemoved || shownFor > 3) return;
        if (manager.Slot.IsActive) { scroll.MoveToTop(); shownFor++; }
        manager.RunInUpdates(15, () => Guard.Run("scrolling the world list", () => TopWhenFirstShown(manager, scroll, shownFor)));
    }

    private static void Update(LegacyWorldListManager manager)
    {
        Managers.Add(manager);
        bool favorites = Sidebar.IsFavoritesMode(manager) && manager.ShowLocallySavedWorlds.Value && !manager.ShowPublishedWorlds.Value;
        if (favorites)
        {
            Favorites.EnsureLoaded(manager.Engine);
            if (manager._localWorlds is FavoriteList current && current.Stamp == Favorites.Stamp) return;
            manager._localWorlds = new FavoriteList(Favorites.Snapshot(), Favorites.Stamp);
        }
        else
        {
            // Leaving Favorite Worlds: drop our list so a later "My Created Worlds" loads the real local worlds again.
            if (manager._localWorlds is not FavoriteList) return;
            manager._localWorlds = null!;
        }
        manager._worldsDirty = true;
        manager._parametersChanged = true;
    }
}
