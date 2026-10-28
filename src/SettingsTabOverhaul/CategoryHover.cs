using System.Collections.Generic;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// The "More Information" panel on the right of the Settings screen shows two dynamic variables, which only the setting
// rows write: each row template carries a HoverDynamicValueSet<string> for its name and one for its description, and
// its FeedItemInterface fills them in. The category button template has neither (found by decoding the screen's cloud
// template, G-Resonite/Inventory/Facets/Templates/Settings), so hovering a category never changed the panel.
//
// This gives every category button the same pair, filled from the button's item: its label and the description
// SettingsFeed wrote for it (the list of groups inside). The buttons are rebuilt with the feed and never saved, so
// the added components go with them.
//
// Only buttons that are showing get the pair. Added to a button while it was folded away in the Advanced folder, the
// hover never fired once the folder opened (only Basic, Advanced and ResoniteModLoader worked in-game), so folded
// buttons are done when the folder opens (AdvancedFolder.TryToggle).
internal static class CategoryHover
{
    public const string NameVariable = "Settings/ActiveSettingName";
    public const string DescriptionVariable = "Settings/ActiveSettingDescription";

    // Buttons already given their pair, so a button is set up once rather than on every item added after it.
    private static readonly HashSet<Slot> Done = [];

    public static void Apply(RootCategoryView view)
    {
        Done.RemoveWhere(s => s.IsDestroyed);
        var added = new List<string>();
        foreach (var data in view.CategoryManager._items.Values)
        {
            var item = data.item;
            var root = data.root;
            if (item is not DataFeedCategory || !item.IsRootItem || root == null || root.IsDestroyed) continue;
            if (!root.IsActive || Done.Contains(root)) continue;
            // A category added after the screen was built (Settings.SettingCategoryAdded) skips SettingsFeed, so it
            // may still have no description.
            var description = item.Description;
            if (string.IsNullOrEmpty(description.content) && SettingsFeed.Contents(view, item.ItemKey) is string contents)
                description = contents;
            if (string.IsNullOrEmpty(description.content)) continue;
            Done.Add(root);
            Add(root, NameVariable, PlainLabel(item));
            Add(root, DescriptionVariable, description);
            added.Add(item.ItemKey);
        }
        if (added.Count > 0) ResoniteMod.Msg("Hover information added to: " + string.Join(", ", added));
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
