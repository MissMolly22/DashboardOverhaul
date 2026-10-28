using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using FrooxEngine;
using Elements.Assets;
using Elements.Core;
using FrooxEngine.UIX;

namespace SettingsTabOverhaul;

// A search box ("(Search Settings)" and a text field) at the right end of the Settings screen's header bar (the strip with the breadcrumbs,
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

    // Resonite's white magnifying glass (the same one ContactsTabOverhaul's search button uses).
    private static readonly System.Uri MagnifierIcon =
        new("resdb:///8037df4e0c1351d7d5de3763dd831958648d0851f9eca3f45869a81f22a642a6.png");

    private const float IconWidth = 40f;
    private const float LabelWidth = 250f;
    private const float TextSize = 30f;

    private static readonly colorX LabelColor = new(0.62f, 0.66f, 0.73f, 1f);
    private static readonly colorX FieldColor = new(0.30f, 0.34f, 0.42f, 1f);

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
        // RectTransform first: IgnoreLayout finds its RectTransform when it's attached, and without one it does
        // nothing, so the bar's layout stretched the box over the breadcrumbs (seen in-game).
        var rect = root.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = new float2(0.50f, 0.12f);
        rect.AnchorMax.Value = new float2(0.985f, 0.88f);
        root.AttachComponent<IgnoreLayout>();

        // [magnifying glass] (Search Settings) [text field                ]
        // The icon and label are plain decoration: they don't take clicks or hover.
        var ui = new UIBuilder(root);
        RadiantUI_Constants.SetupEditorStyle(ui);
        ui.HorizontalLayout(10f, 0f, Alignment.MiddleLeft).ForceExpandWidth.Value = false;
        ui.Style.FlexibleWidth = -1f;
        ui.Style.MinWidth = ui.Style.PreferredWidth = IconWidth;
        var icon = ui.Image(MagnifierIcon);
        icon.PreserveAspect.Value = true;
        icon.InteractionTarget.Value = false;
        ui.Style.MinWidth = ui.Style.PreferredWidth = LabelWidth;
        var label = ui.Text("(Search Settings)", bestFit: false, alignment: Alignment.MiddleLeft, parseRTF: false);
        label.Size.Value = TextSize;
        label.Color.Value = LabelColor;
        ui.Style.MinWidth = ui.Style.PreferredWidth = -1f;
        ui.Style.FlexibleWidth = 1f;
        var field = ui.TextField(parseRTF: false);
        field.Text.HorizontalAlign.Value = TextHorizontalAlignment.Left;
        field.Text.AutoSizeMax.Value = TextSize;
        field.Text.Color.Value = colorX.White;
        // The editor style's field is nearly the colour of the bar behind it. Set through the button's colour
        // drivers, since the button drives the background's tint (normal / hover / pressed).
        field.Slot.GetComponent<Button>()?.SetColors(FieldColor);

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
