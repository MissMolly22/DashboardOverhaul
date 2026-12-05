using System;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using SkyFrost.Base;
using Record = FrooxEngine.Store.Record;

namespace WorldsTabOverhaul;

// Adds two buttons to the Actions grid of the big world window (the one with Get World Orb, Copy World URL...):
//  - "Add to Favorite Worlds" / "Remove from Favorite Worlds", the same list the thumbnail hearts use;
//  - "Set as Cloud Home", which sets the same profile favourite as the inventory's "Set as Home" button, so it's
//    the world Resonite hosts and loads into when the game starts. It needs a second press to confirm, and only shows
//    on worlds that can be a Cloud Home (CanBeHome).
// The window rebuilds that grid whenever the selection changes, so the buttons are added after every rebuild.
internal static class DetailButtons
{
    private const string FavoriteSlotName = "WorldsTabOverhaul - Favorite";
    private const string HomeSlotName = "WorldsTabOverhaul - Cloud Home";
    private const int ConfirmUpdates = 240;   // about four seconds to press again

    public static void AfterUpdateSelected(LegacyWorldDetail __instance)
    {
        if (__instance.World != Userspace.UserspaceWorld || !ModState.Active) return;
        Guard.Run("the world window buttons", () => AddButtons(__instance));
    }

    // Adds the buttons to every open world window (after the mod is switched back on).
    public static void RefreshAll()
    {
        if (!ModState.Active) return;
        foreach (var detail in ModState.InDash<LegacyWorldDetail>()) AddButtons(detail);
    }

    // Takes the buttons back out of every open world window.
    public static void RemoveAll()
    {
        foreach (var detail in ModState.InDash<LegacyWorldDetail>())
        {
            var grid = detail._leftDetailsRoot.Target?.GetComponentInChildren<GridLayout>()?.Slot;
            grid?.FindChild(FavoriteSlotName)?.Destroy();
            grid?.FindChild(HomeSlotName)?.Destroy();
        }
    }

    private static void AddButtons(LegacyWorldDetail detail)
    {
        // Only when the world itself is selected (not one of its sessions), like the engine's world actions.
        if (detail._selectedItem is not Record record || record.IsDeleted) return;
        if (record.OwnerId == null || record.OwnerId.StartsWith("M-", StringComparison.Ordinal)) return;   // machine-local
        // Both buttons change things on your account, so they only appear while you're logged in.
        if (!Favorites.Available(detail.Engine)) return;
        var grid = detail._leftDetailsRoot.Target?.GetComponentInChildren<GridLayout>()?.Slot;
        if (grid == null || grid.FindChild(FavoriteSlotName) != null) return;

        var ui = new UIBuilder(grid);
        detail.SetupStyle(ui);

        var favorite = ui.Button((LocaleString)FavoriteLabel(detail, record));
        favorite.Slot.Name = FavoriteSlotName;
        favorite.LocalPressed += (_, _) => Guard.Try("favouriting a world", () =>
        {
            Favorites.Toggle(detail.Engine, record);
            favorite.LabelText = FavoriteLabel(detail, record);
        });

        if (!CanBeHome(detail, record)) return;
        var home = ui.Button((LocaleString)HomeLabel(detail, record));
        home.Slot.Name = HomeSlotName;
        bool armed = false;
        home.LocalPressed += (_, _) => Guard.Try("setting your Cloud Home", () =>
        {
            if (IsHome(detail, record)) return;
            if (!armed)
            {
                armed = true;
                home.LabelText = "Press again to confirm";
                home.RunInUpdates(ConfirmUpdates, () =>
                {
                    if (home.IsRemoved || !armed) return;
                    armed = false;
                    home.LabelText = HomeLabel(detail, record);
                });
                return;
            }
            armed = false;
            detail.Engine.Cloud.Profile.SetFavorite(FavoriteEntity.Home, HomeUri(detail, record));
            home.LabelText = HomeLabel(detail, record);
        });
    }

    private static string FavoriteLabel(LegacyWorldDetail detail, Record record) =>
        Favorites.Contains(detail.Engine, record) ? "Remove from Favorite Worlds" : "Add to Favorite Worlds";

    private static string HomeLabel(LegacyWorldDetail detail, Record record) =>
        IsHome(detail, record) ? "Your Cloud Home ✓" : "Set as Cloud Home";

    // The same kind of address the inventory stores: the world record's resrec:/// URL.
    private static Uri HomeUri(LegacyWorldDetail detail, Record record) =>
        detail.Cloud.Platform.GetRecordUri(record.OwnerId, record.RecordId);

    // The game's own rule (InventoryBrowser.OnItemSelected only offers "Favorite Home" then): a world of your own, or
    // one in a group whose worlds you can change. Anything else can't be your Cloud Home, so there's no button.
    private static bool CanBeHome(LegacyWorldDetail detail, Record record) =>
        IsHome(detail, record) || record.OwnerId == detail.Cloud.CurrentUserID ||
        detail.Engine.RecordManager.CanModify(record.OwnerId);

    private static bool IsHome(LegacyWorldDetail detail, Record record) =>
        detail.Engine.Cloud.Profile.GetCurrentFavorite(FavoriteEntity.Home) == HomeUri(detail, record);
}
