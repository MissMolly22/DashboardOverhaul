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
//    the world Resonite hosts and loads into when the game starts. It needs a second press to confirm.
// The window rebuilds that grid whenever the selection changes, so the buttons are added after every rebuild.
internal static class DetailButtons
{
    private const string FavoriteSlotName = "WorldsTabOverhaul - Favorite";
    private const string HomeSlotName = "WorldsTabOverhaul - Cloud Home";
    private const int ConfirmUpdates = 240;   // about four seconds to press again

    public static void AfterUpdateSelected(LegacyWorldDetail __instance)
    {
        if (__instance.World != Userspace.UserspaceWorld) return;
        Guard.Run("the world window buttons", () => AddButtons(__instance));
    }

    private static void AddButtons(LegacyWorldDetail detail)
    {
        // Only when the world itself is selected (not one of its sessions), like the engine's world actions.
        if (detail._selectedItem is not Record record || record.IsDeleted) return;
        if (record.OwnerId == null || record.OwnerId.StartsWith("M-", StringComparison.Ordinal)) return;   // machine-local
        var grid = detail._leftDetailsRoot.Target?.GetComponentInChildren<GridLayout>()?.Slot;
        if (grid == null || grid.FindChild(FavoriteSlotName) != null) return;

        var ui = new UIBuilder(grid);
        detail.SetupStyle(ui);

        var favorite = ui.Button((LocaleString)FavoriteLabel(detail, record));
        favorite.Slot.Name = FavoriteSlotName;
        favorite.LocalPressed += (_, _) => Guard.Run("the Favorite Worlds button", () =>
        {
            Favorites.Toggle(detail.Engine, record);
            favorite.LabelText = FavoriteLabel(detail, record);
        });

        var home = ui.Button((LocaleString)HomeLabel(detail, record));
        home.Slot.Name = HomeSlotName;
        bool armed = false;
        home.LocalPressed += (_, _) => Guard.Run("the Set as Cloud Home button", () =>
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

    private static bool IsHome(LegacyWorldDetail detail, Record record) =>
        detail.Engine.Cloud.Profile.GetCurrentFavorite(FavoriteEntity.Home) == HomeUri(detail, record);
}
