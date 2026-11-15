using System.Collections.Generic;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace SettingsTabOverhaul;

// A thumbtack button on every setting row: green when the setting is on the Basic Settings page, dim when it isn't.
// Clicking it pins or unpins the setting (Pins), and the Basic page rebuilds if it's the one showing.
//
// Each row of the screen's template ends in a small layout holding the ⋮⋮ grab button (the one with a
// UIGrabInstancer). The pin is a copy of that button placed just before it, so it looks and reacts the same, with the
// grabbing removed and its icon swapped. Rows are rebuilt with every page and never saved, so the pins go with them.
internal static class PinButtons
{
    private const string PinName = "SettingsTabOverhaul Pin";

    private static readonly colorX PinnedTint = new(0.30f, 0.85f, 0.39f, 1f);
    private static readonly colorX UnpinnedTint = new(1f, 1f, 1f, 0.35f);

    private sealed record Pin(Slot Slot, Image Icon, StaticTexture2D Texture, string Key);

    private static readonly List<Pin> Live = [];

    public static void Attach(RootCategoryView view, DataFeedItem item)
    {
        if (item is DataFeedGroup || !OnPinnablePage(item.Path) || !SettingTypes.IsSettingKey(item.ItemKey)) return;
        if (!view.ItemsManager._items.TryGetValue(item.ItemKey, out var data) || data.root == null || data.root.IsDestroyed) return;
        var grab = data.root.GetComponentInChildren<UIGrabInstancer>();
        if (grab == null) return;
        Live.RemoveAll(p => p.Slot.IsDestroyed);
        if (Live.Any(p => p.Slot.Parent == grab.Slot.Parent)) return;

        var slot = grab.Slot.Duplicate(grab.Slot.Parent);
        slot.Name = PinName;
        slot.PersistentSelf = false;
        slot.OrderOffset = grab.Slot.OrderOffset - 1;
        slot.GetComponent<UIGrabInstancer>()?.Destroy();
        // The ⋮⋮ is the button's only nested Image ("Padding/Icon" in the template). Its tint is driven by the button's
        // hover colours, so it's switched off and the thumbtack drawn in its place by an Image of our own.
        var grabIcon = slot.GetComponentsInChildren<Image>().FirstOrDefault(i => i.Slot != slot);
        var button = slot.GetComponent<Button>();
        if (grabIcon == null || button == null)
        {
            slot.Destroy();
            return;
        }
        grabIcon.Enabled = false;
        var iconSlot = grabIcon.Slot.AddSlot("Thumbtack", persistent: false);
        iconSlot.AttachComponent<RectTransform>();
        var icon = iconSlot.AttachComponent<Image>();
        icon.PreserveAspect.Value = true;
        var texture = iconSlot.AttachComponent<StaticTexture2D>();
        var sprite = iconSlot.AttachComponent<SpriteProvider>();
        sprite.Texture.Target = texture;
        icon.Sprite.Target = sprite;
        var pin = new Pin(slot, icon, texture, item.ItemKey);
        Live.Add(pin);
        Refresh(pin);

        Icons.LoadThumbtack(view.Engine, () => view.RunSynchronously(() => Guard.Run("showing the thumbtack", RefreshAll)));
        button.LocalPressed += (_, _) => Guard.Run("pinning a setting", () =>
        {
            Pins.Toggle(pin.Key);
            RefreshAll();
            // The Basic page shows exactly the pinned settings, so it's rebuilt; other pages only change colour.
            if (view.Path.Count == 1 && view.Path[0] == Layout.BasicKey) view.ForceRegenerate();
        });
    }

    // Category pages, the Basic page and the search results. Not sub-pages (the tracker list): their rows are made by
    // the setting itself, and their keys aren't settings that could go on the Basic page.
    private static bool OnPinnablePage(IReadOnlyList<string>? path) =>
        path != null && (path.Count == 1 || (path.Count == 2 && path[0] == Layout.SearchKey));

    public static void RefreshAll()
    {
        Live.RemoveAll(p => p.Slot.IsDestroyed);
        foreach (var pin in Live) Refresh(pin);
    }

    // Written only when different, since every write fires events.
    private static void Refresh(Pin pin)
    {
        var tint = Pins.IsPinned(pin.Key) ? PinnedTint : UnpinnedTint;
        if (pin.Icon.Tint.Value != tint) pin.Icon.Tint.Value = tint;
        if (pin.Texture.URL.Value != Icons.Thumbtack) pin.Texture.URL.Value = Icons.Thumbtack;
    }

    public static void RemoveAll()
    {
        foreach (var pin in Live)
            if (!pin.Slot.IsDestroyed) pin.Slot.RunSynchronously(pin.Slot.Destroy);
        Live.Clear();
    }
}
