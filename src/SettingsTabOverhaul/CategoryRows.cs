using FrooxEngine;
using FrooxEngine.UIX;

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
        var height = SettingsTabOverhaul.Config?.GetValue(SettingsTabOverhaul.CategoryRowHeight) ?? 0f;
        if (height <= 0f) return;
        foreach (var data in view.CategoryManager._items.Values)
        {
            if (data.item is not DataFeedCategory || !data.item.IsRootItem || data.root == null || data.root.IsDestroyed) continue;
            foreach (var element in data.root.GetComponentsInChildren<LayoutElement>())
            {
                Shrink(data.root, element.PreferredHeight, height);
                Shrink(data.root, element.MinHeight, height);
            }
        }
    }

    // Values are written only when they differ, since every write fires events.
    private static void Shrink(Slot button, Sync<float> field, float height)
    {
        if (!field.IsDriven)
        {
            if (field.Value > height) field.Value = height;
            return;
        }
        foreach (var smooth in button.GetComponentsInChildren<SmoothValue<float>>())
        {
            if (smooth.Value.Target != field) continue;
            foreach (var driver in button.GetComponentsInChildren<BooleanValueDriver<float>>())
            {
                if (driver.TargetField.Target != smooth.TargetValue || driver.FalseValue.Value <= height) continue;
                var scale = height / driver.FalseValue.Value;
                driver.TrueValue.Value *= scale;
                driver.FalseValue.Value = height;
            }
        }
    }
}
