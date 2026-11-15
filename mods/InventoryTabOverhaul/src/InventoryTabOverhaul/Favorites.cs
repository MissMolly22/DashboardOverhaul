using System;
using System.Collections;
using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;
using SkyFrost.Base;
using SpecialItemType = FrooxEngine.InventoryBrowser.SpecialItemType;

namespace InventoryTabOverhaul;

// The one adaptive Favorite button. The game shows a separate "Favorite <type>" button for each kind of special item
// (avatar, camera, keyboard, home world, ...); only one can ever apply, so the toolbar has a single button whose label
// follows the selected item, reads "Unfavorite …" when that item is already your favourite, and greys out otherwise.
//
// Items registered through SpecialItemsLib (art0007i) are handled too: that mod normally adds its own "Set …" button,
// which the toolbar hides, and this button sets and clears its favourites the same way it does.
internal static class Favorites
{
    public readonly record struct Choice(string Noun, FavoriteEntity? Entity, object? Custom, bool IsCurrent);

    // What the Favorite button would do for the selected item, or null if it can't be favourited.
    public static Choice? For(InventoryBrowser browser, InventoryItemUI? selected)
    {
        var item = selected?.Item;
        if (item == null) return null;
        var type = InventoryBrowser.ClassifyItem(selected!);
        var cloud = browser.Cloud;
        bool ownedHere = item.OwnerId == cloud.Platform.GroupId || item.OwnerId == cloud.CurrentUserID;

        (FavoriteEntity entity, string noun)? builtIn = type switch
        {
            SpecialItemType.Avatar => (FavoriteEntity.Avatar, "Avatar"),
            SpecialItemType.VirtualKeyboard when ownedHere => (FavoriteEntity.Keyboard, "Keyboard"),
            SpecialItemType.InteractiveCamera => (FavoriteEntity.Camera, "Camera"),
            SpecialItemType.AudioPlayer => (FavoriteEntity.AudioPlayer, "Audio Player"),
            SpecialItemType.VideoPlayer => (FavoriteEntity.VideoPlayer, "Video Player"),
            SpecialItemType.TextDisplay => (FavoriteEntity.TextDisplay, "Text Display"),
            SpecialItemType.UrlDisplay => (FavoriteEntity.UrlDisplay, "URL Display"),
            SpecialItemType.DocumentDisplay => (FavoriteEntity.DocumentDisplay, "Document Display"),
            SpecialItemType.AudioStreamController => (FavoriteEntity.AudioStreamController, "Stream Controller"),
            SpecialItemType.ProgressBar => (FavoriteEntity.ProgressBar, "Progress Bar"),
            SpecialItemType.WorldLoadingIndicator => (FavoriteEntity.WorldLoadingIndicator, "Loading Bar"),
            SpecialItemType.ColorDialog => (FavoriteEntity.ColorDialog, "Color Picker"),
            SpecialItemType.World when CanSetHome(browser, selected!) => (FavoriteEntity.Home, "Home"),
            _ => null,
        };
        if (builtIn is var (entity, noun))
        {
            var uri = type == SpecialItemType.World ? browser.GetItemWorldUri(selected) : item.GetUrl(cloud.Platform);
            return new Choice(noun, entity, null, uri != null && uri == cloud.Profile.GetCurrentFavorite(entity));
        }

        var custom = SpecialItems.Find(type);
        if (custom != null)
            return new Choice(SpecialItems.NameOf(custom), null, custom, SpecialItems.UriOf(custom) == item.GetUrl(cloud.Platform));
        return null;
    }

    public static void Toggle(InventoryBrowser browser, IButton button, ButtonEventData data)
    {
        var selected = browser.SelectedInventoryItem;
        if (For(browser, selected) is not { } choice) return;
        if (choice.Entity is { } entity) browser.OnSetFavorite(button, data, entity);   // the game's own toggle
        else if (choice.Custom != null) SpecialItems.Toggle(choice.Custom, selected!.Item.GetUrl(browser.Cloud.Platform));
    }

    // The game only offers Favorite Home for worlds you own or can modify (InventoryBrowser.OnItemSelected).
    private static bool CanSetHome(InventoryBrowser browser, InventoryItemUI selected)
    {
        var uri = browser.GetItemWorldUri(selected);
        return uri != null && browser.Cloud.Records.ExtractRecordID(uri, out var ownerId, out _)
               && (ownerId == browser.Cloud.CurrentUserID || browser.Engine.RecordManager.CanModify(ownerId));
    }

    // SpecialItemsLib, reached by reflection so it stays optional.
    private static class SpecialItems
    {
        private static bool _looked;
        private static Type? _mod;

        private static Type? Mod
        {
            get
            {
                if (!_looked)
                {
                    _looked = true;
                    _mod = AccessTools.TypeByName("SpecialItemsLib.SpecialItemsLib");
                }
                return _mod;
            }
        }

        public static object? Find(SpecialItemType type)
        {
            if (type == SpecialItemType.None || Mod == null) return null;
            try
            {
                if (AccessTools.Property(Mod, "CustomItems")?.GetValue(null) is not IDictionary items) return null;
                foreach (var entry in items.Values)
                    if (entry != null && Equals(AccessTools.Property(entry.GetType(), "ItemType")?.GetValue(entry), type)) return entry;
            }
            catch (Exception ex)
            {
                ResoniteMod.Debug("Could not read SpecialItemsLib's items: " + ex.Message);
            }
            return null;
        }

        public static string NameOf(object entry) =>
            AccessTools.Property(entry.GetType(), "ReadableName")?.GetValue(entry) as string ?? "Item";

        public static Uri? UriOf(object entry) => AccessTools.Field(entry.GetType(), "Uri")?.GetValue(entry) as Uri;

        // Same as SpecialItemsLib's own button: set (or clear, if it's already this item) and save its config.
        public static void Toggle(object entry, Uri? uri)
        {
            if (Mod == null) return;
            AccessTools.Field(entry.GetType(), "Uri")?.SetValue(entry, UriOf(entry) == uri ? null : uri);
            var config = AccessTools.Field(Mod, "config")?.GetValue(null) as ModConfiguration;
            var key = AccessTools.Field(Mod, "CUSTOM_ITEMS_KEY")?.GetValue(null) as ModConfigurationKey;
            var items = AccessTools.Property(Mod, "CustomItems")?.GetValue(null);
            if (config != null && key != null && items != null) config.Set(key, items);
            AccessTools.Method(Mod, "ReprocessItems")?.Invoke(null, null);
        }
    }
}
