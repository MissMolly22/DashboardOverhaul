using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using FrooxEngine;
using Elements.Assets;
using FrooxEngine.UIX;

namespace SettingsTabOverhaul;

// A "Search settings…" box at the right end of the Settings screen's header bar (the strip with the breadcrumbs,
// which is mostly empty). Typing opens the search results page, [Search, "q:text"] (SearchFeed); clearing the box goes
// back to the page that was open before. Picking a category while searching clears the box.
//
// The box is a non-persistent child of the breadcrumb bar with IgnoreLayout, anchored to the right, so the bar's own
// layout and the saved dash are left alone. One per Settings view.
internal static class SearchBox
{
    private const string Name = "SettingsTabOverhaul Search";

    // Typing waits this many updates (about a fifth of a second) before searching, so each key doesn't rebuild the page.
    private const int DelayUpdates = 12;

    private sealed class State
    {
        public Slot Root = null!;
        public Text Text = null!;
        public List<string>? Before;
        public int Version;
        public bool Clearing;
    }

    private static readonly ConditionalWeakTable<RootCategoryView, State> States = new();

    public static void Ensure(RootCategoryView view)
    {
        if (States.TryGetValue(view, out var existing) && !existing.Root.IsDestroyed) return;
        var bar = view.Slot.GetComponentInChildren<BreadcrumbManager>()?.Slot;
        if (bar == null) return;

        var root = bar.AddSlot(Name, persistent: false);
        root.AttachComponent<IgnoreLayout>();
        var rect = root.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = new Elements.Core.float2(0.64f, 0.14f);
        rect.AnchorMax.Value = new Elements.Core.float2(0.99f, 0.86f);

        var ui = new UIBuilder(root);
        RadiantUI_Constants.SetupEditorStyle(ui);
        var field = ui.TextField(parseRTF: false);
        field.Text.NullContent.Value = "<i><alpha=#88>Search settings…</i>";
        field.Text.HorizontalAlign.Value = TextHorizontalAlignment.Left;

        var state = new State { Root = root, Text = field.Text };
        States.AddOrUpdate(view, state);
        if (field.Editor.Target is { } editor)
            editor.LocalEditingChanged += _ => Guard.Run("searching settings", () => Changed(view, state));
        view.PathCategoryChanged += path => Guard.Run("searching settings", () => PathChanged(view, state, path));
    }

    private static void Changed(RootCategoryView view, State state)
    {
        if (state.Clearing) return;
        var version = ++state.Version;
        view.RunInUpdates(DelayUpdates, () => Guard.Run("searching settings", () =>
        {
            if (version == state.Version && !state.Root.IsDestroyed) Search(view, state, state.Text.Content.Value?.Trim() ?? "");
        }));
    }

    private static void Search(RootCategoryView view, State state, string query)
    {
        var onResults = view.Path.Count > 0 && view.Path[0] == Layout.SearchKey;
        if (query.Length == 0)
        {
            if (onResults) view.SetCategoryPath(state.Before is { Count: > 0 } before ? before : [Layout.BasicKey]);
            return;
        }
        if (!onResults) state.Before = view.Path.ToList();
        var target = new List<string> { Layout.SearchKey, Layout.QueryPrefix + query };
        if (!view.Path.SequenceEqual(target)) view.SetCategoryPath(target);
    }

    // Leaving the results (a category button, a breadcrumb) empties the box, without searching again.
    private static void PathChanged(RootCategoryView view, State state, IReadOnlyList<string> path)
    {
        if (state.Root.IsDestroyed || (path.Count > 0 && path[0] == Layout.SearchKey)) return;
        if (string.IsNullOrEmpty(state.Text.Content.Value)) return;
        state.Clearing = true;
        try { state.Text.Content.Value = ""; }
        finally { state.Clearing = false; }
        state.Version++;
    }

    public static void RemoveAll()
    {
        foreach (var (_, state) in States)
            if (!state.Root.IsDestroyed) state.Root.RunSynchronously(state.Root.Destroy);
        States.Clear();
    }
}
