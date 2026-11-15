using System.Linq;
using System.Text;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;

namespace SettingsTabOverhaul;

// Debug aid (log_layout): the Settings screen is a template loaded from Resonite's own files, so its insides aren't in
// the game's code. This writes its slots and components to the log once, so a layout change can be worked out from
// the log instead of by guessing.
internal static class LayoutLog
{
    private const int MaxLines = 4000;
    private static bool _done;

    public static void Once(RootCategoryView view)
    {
        if (_done || SettingsTabOverhaul.Config?.GetValue(SettingsTabOverhaul.LogLayout) != true) return;
        _done = true;
        // Give the screen a moment to finish building its buttons and the first page.
        view.RunInUpdates(60, () => Guard.Run("logging the Settings layout", () => Write(view)));
    }

    private static void Write(RootCategoryView view)
    {
        var root = view.Slot.GetComponentInParents<Facet>()?.Slot ?? view.Slot;
        var text = new StringBuilder();
        var lines = 0;
        Walk(root, 0, text, ref lines);
        text.AppendLine("Category buttons:");
        foreach (var data in view.CategoryManager._items.Values)
            text.AppendLine($"  {data.item?.ItemKey} -> {data.root?.Name} ({data.@interface?.GetType().Name})");
        ResoniteMod.Msg("Settings screen layout:\n" + text);
    }

    private static void Walk(Slot slot, int depth, StringBuilder text, ref int lines)
    {
        if (++lines > MaxLines) return;
        var indent = new string(' ', depth * 2);
        text.Append(indent).Append(slot.Name).Append(slot.ActiveSelf ? "" : " (inactive)").Append(": ");
        text.AppendLine(string.Join(", ", slot.Components.Select(Describe)));
        foreach (var child in slot.Children) Walk(child, depth + 1, text, ref lines);
    }

    private static string Describe(Component component) => component switch
    {
        Text t => $"Text \"{t.Content.Value}\"",
        IDynamicVariable v => $"{component.GetType().Name} \"{v.VariableName}\"",
        LocaleStringDriver l => $"LocaleStringDriver \"{l.Key.Value}\"",
        _ => component.GetType().Name,
    };
}
