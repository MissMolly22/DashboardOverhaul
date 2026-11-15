using System.Collections.Generic;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// The category buttons are 64 high in the screen's template, with no gaps. The game's own categories fit, but with
// Basic and Advanced added the last ones (Integrations, Misc) end up under the dash's bottom bar, where they can't be
// clicked. This scales every category button down (config category_row_height) so the whole list fits again.
//
// The height comes from the button's contents as much as its background, so everything vertical is scaled by the
// same factor (height / 64):
//   - the Background's LayoutElement.PreferredHeight, which is driven: a BooleanValueDriver<float> (64 normally,
//     80.3 for the open category) feeds a SmoothValue<float> that drives it, so the driver's two values are scaled;
//   - the top/bottom padding of the layouts in the button (4.5 around the button, 11.8 around the icon and label);
//   - the label's text size (32).
// Shrinking the background alone changed nothing in-game: the label plus its padding is already 64 high.
//
// Each button is scaled once. The buttons are rebuilt with the feed and never saved, so the change goes with them.
internal static class CategoryRows
{
    public const float DefaultHeight = 52f;

    // The template's button height, used when the button has no height driver to read it from.
    private const float TemplateHeight = 64f;

    private static readonly HashSet<Slot> Done = [];

    public static void Apply(RootCategoryView view)
    {
        var height = SettingsTabOverhaul.Config?.GetValue(SettingsTabOverhaul.CategoryRowHeight) ?? DefaultHeight;
        if (height <= 0f) return;
        Done.RemoveWhere(s => s.IsDestroyed);
        var changed = new List<string>();
        foreach (var data in view.CategoryManager._items.Values)
        {
            var button = data.root;
            if (data.item is not DataFeedCategory || !data.item.IsRootItem || button == null || button.IsDestroyed) continue;
            if (!Done.Add(button)) continue;
            var scale = height / (HeightDriver(button)?.FalseValue.Value ?? TemplateHeight);
            if (scale >= 1f) continue;
            Scale(button, scale);
            changed.Add(data.item.ItemKey);
        }
        if (changed.Count > 0) ResoniteMod.Debug($"Category buttons scaled to height {height}: " + string.Join(", ", changed));
    }

    private static void Scale(Slot button, float scale)
    {
        if (HeightDriver(button) is { } driver)
        {
            driver.FalseValue.Value *= scale;
            driver.TrueValue.Value *= scale;
        }
        foreach (var element in button.GetComponentsInChildren<LayoutElement>())
        {
            ScaleIfSet(element.MinHeight, scale);
            ScaleIfSet(element.PreferredHeight, scale);
        }
        foreach (var layout in button.GetComponentsInChildren<HorizontalLayout>())
        {
            ScaleIfSet(layout.PaddingTop, scale);
            ScaleIfSet(layout.PaddingBottom, scale);
        }
        foreach (var layout in button.GetComponentsInChildren<VerticalLayout>())
        {
            ScaleIfSet(layout.PaddingTop, scale);
            ScaleIfSet(layout.PaddingBottom, scale);
            ScaleIfSet(layout.Spacing, scale);
        }
        foreach (var layout in button.GetComponentsInChildren<OverlappingLayout>())
        {
            ScaleIfSet(layout.PaddingTop, scale);
            ScaleIfSet(layout.PaddingBottom, scale);
        }
        foreach (var text in button.GetComponentsInChildren<Text>())
            ScaleIfSet(text.Size, scale);
    }

    // Plain values only (a driven one is overwritten anyway, and -1 means "not set" on a LayoutElement).
    private static void ScaleIfSet(Sync<float> field, float scale)
    {
        if (!field.IsDriven && field.Value > 0f) field.Value *= scale;
    }

    // The BooleanValueDriver<float> feeding the SmoothValue<float> that drives a LayoutElement's PreferredHeight. Found
    // by its references rather than field.IsDriven: on a button that was just built the drive isn't hooked up yet.
    private static BooleanValueDriver<float>? HeightDriver(Slot button)
    {
        foreach (var element in button.GetComponentsInChildren<LayoutElement>())
            foreach (var smooth in button.GetComponentsInChildren<SmoothValue<float>>())
            {
                if (smooth.Value.Target != element.PreferredHeight) continue;
                foreach (var driver in button.GetComponentsInChildren<BooleanValueDriver<float>>())
                    if (driver.TargetField.Target == smooth.TargetValue) return driver;
            }
        return null;
    }
}
