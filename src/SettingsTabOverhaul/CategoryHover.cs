using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace SettingsTabOverhaul;

// The "More Information" panel on the right of the Settings screen shows two dynamic variables, which only the setting
// rows write: each row template carries a HoverDynamicValueSet<string> for its name and one for its description, and
// its FeedItemInterface fills them in. The category button template has neither (found by decoding the screen's cloud
// template, G-Resonite/Inventory/Facets/Templates/Settings), so hovering a category never changed the panel.
//
// This gives every category button the same pair, filled from the button's item: its label and the description
// SettingsFeed wrote for it (the list of groups inside). The buttons are rebuilt with the feed and never saved, so
// the added components go with them.
internal static class CategoryHover
{
    public const string NameVariable = "Settings/ActiveSettingName";
    public const string DescriptionVariable = "Settings/ActiveSettingDescription";

    // Buttons already given their pair, so a button is set up once rather than on every item added after it.
    private static readonly HashSet<Slot> Done = [];

    public static void Apply(RootCategoryView view)
    {
        Done.RemoveWhere(s => s.IsDestroyed);
        foreach (var data in view.CategoryManager._items.Values)
        {
            var item = data.item;
            var root = data.root;
            if (item is not DataFeedCategory || !item.IsRootItem || root == null || root.IsDestroyed || !Done.Add(root)) continue;
            if (string.IsNullOrEmpty(item.Description.content)) continue;
            Add(root, NameVariable, PlainLabel(item));
            Add(root, DescriptionVariable, item.Description);
        }
    }

    private static void Add(Slot button, string variable, LocaleString value)
    {
        var hover = button.AttachComponent<HoverDynamicValueSet<string>>();
        hover.Persistent = false;
        hover.VariableName.Value = variable;
        hover.SetValueOnBeginHover.Value = true;
        // Clear the panel again on leaving, like the setting rows do.
        hover.SetValueOnEndHover.Value = true;
        hover.ValueOnBeginHover.AssignLocaleString(value);
    }

    // Category labels are indented with a "    {0}" format (SettingsFeed.DescribeCategory) and the Advanced label has
    // a ▸ / ▾ in front; the panel title gets the bare name.
    private static LocaleString PlainLabel(DataFeedItem item)
    {
        if (item.ItemKey == Layout.AdvancedKey) return Layout.AdvancedLabel;
        var label = item.Label;
        return new LocaleString(label.content, null, label.isLocaleKey, label.isContinuous, label.arguments);
    }
}
