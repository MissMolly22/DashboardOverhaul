using System.Collections.Generic;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// The category buttons are 64 high in the screen's template, with no gaps. The game's own categories fit, but with
// Basic and Advanced added the last ones (Integrations, Misc) end up under the dash's bottom bar, where they can't be
// clicked. This makes every category button shorter (config category_row_height) so the whole list fits again.
//
// The height isn't a plain value: in the template the Background's LayoutElement.PreferredHeight is driven by a
// SmoothValue<float>, whose target comes from a BooleanValueDriver<float> (64 normally, 80.3 for the open category).
// Writing the height directly is overwritten next frame, so the driver's two values are scaled instead; the open
// category still grows by the same proportion. A height nothing drives is set directly.
//
// The buttons are rebuilt with the feed and never saved, so the change goes with them.
internal static class CategoryRows
{
    public static void Apply(RootCategoryView view)
    {
        var height = SettingsTabOverhaul.Config?.GetValue(SettingsTabOverhaul.CategoryRowHeight) ?? DefaultHeight;
        if (height <= 0f) return;
        var changed = new List<string>();
        foreach (var data in view.CategoryManager._items.Values)
        {
            if (data.item is not DataFeedCategory || !data.item.IsRootItem || data.root == null || data.root.IsDestroyed) continue;
            var any = false;
            foreach (var element in data.root.GetComponentsInChildren<LayoutElement>())
            {
                any |= Shrink(data.root, element.PreferredHeight, height);
                any |= Shrink(data.root, element.MinHeight, height);
            }
            if (any) changed.Add(data.item.ItemKey);
        }
        if (changed.Count > 0) ResoniteMod.Msg($"Category buttons set to height {height}: " + string.Join(", ", changed));
    }

    public const float DefaultHeight = 52f;

    // Values are written only when they differ, since every write fires events. The drive chain is looked for by its
    // references rather than field.IsDriven: on a button that was just built the drive isn't hooked up yet, so
    // IsDriven is still false and a direct write is overwritten a frame later (seen in-game).
    // True if anything was changed.
    private static bool Shrink(Slot button, Sync<float> field, float height)
    {
        var driven = false;
        var changed = false;
        foreach (var smooth in button.GetComponentsInChildren<SmoothValue<float>>())
        {
            if (smooth.Value.Target != field) continue;
            driven = true;
            foreach (var driver in button.GetComponentsInChildren<BooleanValueDriver<float>>())
            {
                if (driver.TargetField.Target != smooth.TargetValue || driver.FalseValue.Value <= height) continue;
                var scale = height / driver.FalseValue.Value;
                driver.TrueValue.Value *= scale;
                driver.FalseValue.Value = height;
                changed = true;
            }
        }
        if (!driven && !field.IsDriven && field.Value > height)
        {
            field.Value = height;
            changed = true;
        }
        return changed;
    }
}
