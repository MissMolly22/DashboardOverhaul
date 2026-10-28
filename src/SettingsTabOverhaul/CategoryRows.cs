using FrooxEngine;
using FrooxEngine.UIX;

namespace SettingsTabOverhaul;

// The category buttons are 64 high in the screen's template, with no gaps. The game's own categories fit, but with
// Basic and Advanced added the last ones (Integrations, Misc) end up under the dash's bottom bar, where they can't be
// clicked. This makes every category button shorter (config category_row_height) so the whole list fits again.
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
            // Every layout element in the button that asks for more height than the row gets (in the template that's
            // the Background's PreferredHeight of 64). Written only when it differs, since every write fires events.
            foreach (var element in data.root.GetComponentsInChildren<LayoutElement>())
            {
                if (element.PreferredHeight.Value > height) element.PreferredHeight.Value = height;
                if (element.MinHeight.Value > height) element.MinHeight.Value = height;
            }
        }
    }
}
