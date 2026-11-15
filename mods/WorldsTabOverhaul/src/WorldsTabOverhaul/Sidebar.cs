using System;
using System.Collections.Generic;
using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using ResoniteModLoader;

namespace WorldsTabOverhaul;

// Rebuilds the Worlds tab's left-hand list as:
//   Everything, Active Sessions, Popular Worlds,
//   My Worlds ▸ (Contacts Sessions, Favorite Worlds, My Created Worlds, Group Worlds),
//   Topics and Tags ▸ (every other engine category),
//   Custom Search (the engine's own footer button, renamed in Labels).
//
// The dash layout is saved to the cloud, so the engine's buttons are never moved, hidden or relabelled. Instead a
// non-persistent overlay is drawn on top of them, inside the same panel, with an opaque background that also swallows
// clicks. Its buttons are ordinary DataPresets that reuse the engine buttons' own preset entries, so pressing one does
// exactly what the engine button would, and they light up the same way. Removing the mod leaves the original list.
internal static class Sidebar
{
    private const string OverlayName = "WorldsTabOverhaul.Sidebar";
    private const string EngineButtonPrefix = "Button - ";

    private const float RowHeight = 52f;
    private const float FolderRowHeight = 46f;
    private const float FolderIndent = 18f;
    private const float Spacing = 6f;
    private const float IconSize = 28f;
    private const float TextMax = 26f;

    // All opaque, so the engine's buttons underneath never show through. Hex codes are sRGB, as the dash shows them.
    private static readonly colorX Background = colorX.FromHexCode("#101217");
    private static readonly colorX RowColor = colorX.FromHexCode("#2a2f3a");
    private static readonly colorX ChildRowColor = colorX.FromHexCode("#22262f");
    private static readonly colorX ActiveColor = colorX.FromHexCode("#7b4fc4");   // a clear purple, in the family of Resonite's tab colour
    private static readonly colorX FolderColor = colorX.FromHexCode("#34437a");
    private static readonly colorX FolderLitColor = colorX.FromHexCode("#5a78d6");
    private static readonly colorX GuideColor = colorX.FromHexCode("#4a5888");

    private const string Everything = "World.Category.Everything";
    private const string ActiveSessions = "World.Category.ActiveSessions";
    private const string MyWorlds = "World.Category.MyWorlds";
    private const string GroupWorlds = "World.Category.GroupWorlds";
    private const string ContactsSessions = "World.Category.ContactsSessions";
    private static readonly string[] PlacedKeys = [Everything, ActiveSessions, MyWorlds, GroupWorlds, ContactsSessions];

    private sealed class State(WorldFilterFacetPreset preset, Slot overlay, ValueField<bool> favoritesMode)
    {
        public readonly WorldFilterFacetPreset Preset = preset;
        public readonly Slot Overlay = overlay;
        public readonly ValueField<bool> FavoritesMode = favoritesMode;
        public readonly GridContainer? Grid = FindGrid(preset);
        public readonly List<Folder> Folders = [];
        public readonly List<Action> Refreshers = [];
        public bool LayoutDone;
    }

    private sealed class Folder(string name, Text arrow)
    {
        public readonly string Name = name;
        public readonly Text Arrow = arrow;
        public readonly List<Slot> Rows = [];
        public readonly List<DataPreset> Presets = [];
        public bool Open;
    }

    private static readonly List<State> States = [];

    // The facet's own container: usually a parent, but facets can sit in a FacetsRoot outside the container's slot.
    private static GridContainer? FindGrid(WorldFilterFacetPreset preset)
    {
        var grid = preset.Slot.GetComponentInParents<GridContainer>();
        if (grid != null) return grid;
        var facetsRoot = preset.Slot.Parent;
        return preset.World.RootSlot.GetComponentInChildren<GridContainer>(g => g.FacetsRoot.Target == facetsRoot);
    }

    // Which folder was open, remembered for the session so a rebuilt dash looks the same.
    private static string? _openFolder;

    private static bool _warnedMissing;

    // A new facet (first dash, or the engine upgrading it) is built here; a saved one is restored via OnLoading.
    public static void AfterBuild(WorldFilterFacetPreset __instance) => Schedule(__instance);

    public static void AfterLoading(FacetPreset __instance)
    {
        if (__instance is WorldFilterFacetPreset preset) Schedule(preset);
    }

    private static void Schedule(WorldFilterFacetPreset preset)
    {
        if (!ModState.SidebarActive || preset.World != Userspace.UserspaceWorld) return;
        // Wait for loading (and any version upgrade rebuild) to finish; Apply skips facets it has already done.
        preset.RunInUpdates(3, () => Guard.Run("building the Worlds list", () => Apply(preset)));
    }

    public static bool IsFavoritesMode(LegacyWorldListManager manager)
    {
        States.RemoveAll(s => s.Overlay.IsRemoved);
        var grid = manager.Slot.GetComponentInParents<GridContainer>();
        foreach (var state in States)
            if (grid != null && state.Grid == grid) return state.FavoritesMode.Value.Value;
        return States.Count == 1 && States[0].FavoritesMode.Value.Value;
    }

    // The Custom Search covers sit on the engine's footer button, outside the overlay, so they're tracked separately.
    private static readonly List<Slot> Covers = [];

    // Takes out every overlay and cover, and puts the search bar back above the list if the mod had moved it.
    public static void RemoveAll()
    {
        foreach (var state in States)
        {
            if (!state.Overlay.IsRemoved) state.Overlay.Destroy();
            if (state.Grid != null && !state.Grid.IsRemoved) GridLayoutTweaks.Apply(state.Grid, wantBottom: false);
        }
        States.Clear();
        foreach (var cover in Covers)
            if (!cover.IsRemoved) cover.Destroy();
        Covers.Clear();
    }

    // Builds the sidebar on every Worlds filter in the dash (used when the mod or the setting is switched back on).
    public static void ApplyAll()
    {
        foreach (var preset in ModState.InDash<WorldFilterFacetPreset>()) Schedule(preset);
    }

    // The search_bar_at_bottom setting changed: let the next tick move the search row to match.
    public static void RedoLayout()
    {
        foreach (var state in States) state.LayoutDone = false;
    }

    private static void Apply(WorldFilterFacetPreset preset)
    {
        if (preset.IsRemoved) return;

        // The engine's buttons, by locale key, in the engine's order; they all sit in one vertical layout.
        var engineButtons = new List<(string Key, DataPreset Preset)>();
        Slot? layout = null;
        foreach (var dataPreset in preset.Slot.GetComponentsInChildren<DataPreset>())
        {
            string name = dataPreset.Slot.Name;
            if (!name.StartsWith(EngineButtonPrefix, StringComparison.Ordinal)) continue;
            engineButtons.Add((name.Substring(EngineButtonPrefix.Length), dataPreset));
            layout ??= dataPreset.Slot.Parent;
        }
        var presetRoots = preset.Slot.FindChild("Presets");
        if (layout == null || presetRoots == null)
        {
            if (!_warnedMissing) ResoniteMod.Warn("Could not find the Worlds list buttons; leaving the list as it is.");
            _warnedMissing = true;
            return;
        }
        if (layout.FindChild(OverlayName) != null) return;

        var overlay = layout.AddSlot(OverlayName, persistent: false);
        overlay.OrderOffset = long.MaxValue / 2;   // drawn (and hit) after the engine's buttons
        overlay.AttachComponent<RectTransform>();
        overlay.AttachComponent<IgnoreLayout>();
        overlay.AttachComponent<Image>().Tint.Value = Background;
        // A button with nothing to do, so presses on the empty area stop here instead of reaching the hidden list.
        overlay.AttachComponent<Button>().ColorDrivers.Clear();
        var favoritesMode = overlay.AttachComponent<ValueField<bool>>();
        var state = new State(preset, overlay, favoritesMode);

        var ui = new UIBuilder(overlay);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        var list = ui.VerticalLayout(Spacing, 4f, 4f, 4f, 4f, Alignment.TopCenter);
        list.ForceExpandHeight.Value = false;

        DataPreset? Find(string key) => engineButtons.Find(b => b.Key == key).Preset;

        // Top level.
        CopyButton(ui, state, Find(Everything), Everything, RowHeight);
        CopyButton(ui, state, Find(ActiveSessions), ActiveSessions, RowHeight);
        PopularButton(ui, state, presetRoots, RowHeight);
        ui.Spacer(4f);

        // My Worlds.
        var myWorlds = AddFolder(ui, state, "My Worlds");
        AddToFolder(ui, myWorlds, h => CopyButton(ui, state, Find(ContactsSessions), ContactsSessions, h));
        AddToFolder(ui, myWorlds, h => FavoritesButton(ui, state, presetRoots, h));
        AddToFolder(ui, myWorlds, h => CopyButton(ui, state, Find(MyWorlds), MyWorlds, h, "My Created Worlds"));
        AddToFolder(ui, myWorlds, h => CopyButton(ui, state, Find(GroupWorlds), GroupWorlds, h));

        // Topics and Tags: everything else, in the engine's order, so new engine categories land here too.
        var topics = AddFolder(ui, state, "Topics and Tags");
        foreach (var (key, enginePreset) in engineButtons)
        {
            if (Array.IndexOf(PlacedKeys, key) >= 0) continue;
            AddToFolder(ui, topics, h => CopyButton(ui, state, enginePreset, key, h));
        }

        foreach (var folder in state.Folders) SetOpen(folder, folder.Name == _openFolder);
        States.Add(state);
        Tick(state);

        CoverCustomButton(preset, state);
        // The Worlds screen lays out its panels only when the tab is first opened, so keep trying on each tick.
        if (state.Grid != null)
        {
            state.Refreshers.Add(() =>
            {
                if (!state.LayoutDone && !state.Grid.IsRemoved)
                    state.LayoutDone = GridLayoutTweaks.Apply(state.Grid, WorldsTabOverhaul.Get(WorldsTabOverhaul.SearchBarAtBottom));
            });
        }
    }

    // A copy of an engine button: same icon and label (unless renamed), and the engine button's own preset entries.
    private static DataPreset? CopyButton(UIBuilder ui, State state, DataPreset? enginePreset, string key, float height, string? rename = null)
    {
        if (enginePreset == null) return null;
        var icon = enginePreset.Slot.GetComponentInChildren<StaticTexture2D>()?.URL.Value;
        var dataPreset = PresetButton(ui, state, rename != null ? (LocaleString)rename : key.AsLocaleKey(), icon, key, height, favorites: false);
        foreach (var entry in enginePreset.Entries)
            if (entry != null) dataPreset.Entries.Add(entry);
        return dataPreset;
    }

    private static DataPreset PopularButton(UIBuilder ui, State state, Slot presetRoots, float height) =>
        NewButton(ui, state, "Popular Worlds", OfficialAssets.Common.Icons.Star, presetRoots, height, favorites: false,
            "Only Worlds", "Public Worlds", "Default Session Filter", "All Access Sessions", "Popular Sort", "Default Paging");

    // Only the machine-saved-worlds source is on; FavoritesFeed swaps our favourites in for that list. "Public Worlds"
    // clears the owner / own-worlds / featured filters a previous button may have left set.
    private static DataPreset FavoritesButton(UIBuilder ui, State state, Slot presetRoots, float height)
    {
        var favorites = NewButton(ui, state, "Favorite Worlds", OfficialAssets.Common.Icons.Heart, presetRoots, height, favorites: true,
            "Public Worlds", "NoOwner", "Default Session Filter", "All Access Sessions", "Default Sort", "Default Paging");
        AddValue(favorites, "Worlds.ShowOpenedWorlds", false);
        AddValue(favorites, "Worlds.ShowSessions", false);
        AddValue(favorites, "Worlds.ShowPublishedWorlds", false);
        AddValue(favorites, "Worlds.ShowLocalWorlds", true);
        // The same pink as a favourited heart on a thumbnail.
        var heart = favorites.Slot.FindChild("Icon")?.GetComponent<Image>();
        if (heart != null) heart.Tint.Value = Thumbnails.Pink;
        return favorites;
    }

    // A button the engine doesn't have, made from the engine's named preset groups like its own buttons are.
    private static DataPreset NewButton(UIBuilder ui, State state, string label, Uri icon, Slot presetRoots, float height,
        bool favorites, params string[] roots)
    {
        var dataPreset = PresetButton(ui, state, (LocaleString)label, icon, label, height, favorites);
        foreach (string root in roots)
        {
            var slot = presetRoots.FindChild(root);
            if (slot == null)
            {
                ResoniteMod.Warn($"The Worlds list has no \"{root}\" preset any more; {label} may not filter as intended.");
                continue;
            }
            foreach (var entry in slot.GetComponents<IDataPresetEntry>()) dataPreset.Entries.Add(entry);
        }
        AddValue(dataPreset, "Worlds.HiddenSearchTerm", "");
        return dataPreset;
    }

    // Lights up like the engine's buttons, plus an entry that says whether this is the Favorite Worlds button.
    private static DataPreset PresetButton(UIBuilder ui, State state, LocaleString label, Uri? icon, string name, float height, bool favorites)
    {
        var color = height < RowHeight ? ChildRowColor : RowColor;
        var (button, _) = Row(ui, "WorldsTabOverhaul - " + name, height, icon, label, color);
        var dataPreset = button.Slot.AttachComponent<DataPreset>();

        var mode = button.Slot.AttachComponent<DataPresetValue<bool>>();
        mode.TargetField.Target = state.FavoritesMode.Value;
        mode.PresetValue.Value = favorites;
        dataPreset.Entries.Add(mode);

        BindColor(state, button, () => IsCurrent(dataPreset), color, ActiveColor);
        return dataPreset;
    }

    // One list row: rounded background, a fixed-size icon on the left, and a left-aligned label that's the same size
    // on every row (the engine's own buttons give the icon a third of the width and size each label to fit).
    private static (Button Button, Text Label) Row(UIBuilder ui, string name, float height, Uri? icon, LocaleString label, colorX color)
    {
        ui.Style.MinHeight = height;
        ui.Style.PreferredHeight = height;
        ui.Next(name);
        return RowVisual(ui.Current, ui.Style.PassThroughVerticalMovement, icon, label, color);
    }

    private static (Button Button, Text Label) RowVisual(Slot slot, bool passThroughVertical, Uri? icon, LocaleString label, colorX color)
    {
        var background = slot.AttachComponent<Image>();
        background.Sprite.Target = RadiantUI_Constants.GetButtonSprite(slot.World);
        background.NineSliceSizing.Value = NineSliceSizing.RectHeight;
        background.Tint.Value = color;
        var button = slot.AttachComponent<Button>();
        button.PassThroughVerticalMovement.Value = passThroughVertical;
        ButtonTint.UseBaseColor(button, color);

        float textLeft = 14f;
        if (icon != null)
        {
            var iconRect = slot.AddSlot("Icon").AttachComponent<RectTransform>();
            iconRect.AnchorMin.Value = new float2(0f, 0.5f);
            iconRect.AnchorMax.Value = new float2(0f, 0.5f);
            iconRect.OffsetMin.Value = new float2(12f, -IconSize / 2f);
            iconRect.OffsetMax.Value = new float2(12f + IconSize, IconSize / 2f);
            var image = iconRect.Slot.AttachComponent<Image>();
            image.Sprite.Target = iconRect.Slot.AttachSprite(icon);
            image.PreserveAspect.Value = true;
            image.InteractionTarget.Value = false;
            textLeft = 12f + IconSize + 12f;
        }

        var textRect = slot.AddSlot("Label").AttachComponent<RectTransform>();
        textRect.OffsetMin.Value = new float2(textLeft, 0f);
        textRect.OffsetMax.Value = new float2(-30f, 0f);   // room for a folder's arrow
        var text = textRect.Slot.AttachComponent<Text>();
        text.LocaleContent = label;
        text.AutoSize = true;
        text.AutoSizeMax.Value = TextMax;
        text.AutoSizeMin.Value = 12f;
        text.Color.Value = colorX.White;
        text.HorizontalAlign.Value = TextHorizontalAlignment.Left;
        text.VerticalAlign.Value = TextVerticalAlignment.Middle;
        text.InteractionTarget.Value = false;
        return (button, text);
    }

    // Sets the button's base colour (hover and press shades are derived from it) from its state on every tick. The
    // DataPreset's own IsActive output doesn't raise change events, so the state is checked rather than listened for.
    private static void BindColor(State state, Button button, Func<bool> active, colorX off, colorX on)
    {
        void Update()
        {
            if (button.IsRemoved) return;
            var color = active() ? on : off;
            if (button.BaseColor.Value != color) button.BaseColor.Value = color;
        }
        Update();
        state.Refreshers.Add(Update);
    }

    // The same test DataPreset uses for IsActive: every entry already holds its preset value. Checking it directly
    // means the highlight is right even when the DataPreset hasn't re-evaluated yet.
    private static bool IsCurrent(DataPreset dataPreset)
    {
        if (dataPreset.IsRemoved) return false;
        foreach (var entry in dataPreset.Entries)
            if (entry != null && entry.IsValidEntry && !entry.IsTargetSet) return false;
        return true;
    }

    // A few times a second while the sidebar exists: cheap (a couple of dozen field compares, writes only on change).
    private static void Tick(State state)
    {
        if (Guard.Disabled || state.Overlay.IsRemoved) return;
        foreach (var refresh in state.Refreshers) refresh();
        state.FavoritesMode.RunInUpdates(6, () => Guard.Run("updating the Worlds list", () => Tick(state)));
    }

    // The engine's own "Custom Search" button (footer) gets a cover in the same style; pressing it flips the filter
    // panel between the category list and the custom search settings, exactly like the engine button.
    private static void CoverCustomButton(WorldFilterFacetPreset preset, State state)
    {
        var panner = preset.Slot.GetComponentInChildren<AxisMultiViewportPanner>();
        if (panner == null) return;
        Button? custom = null;
        foreach (var button in preset.Slot.GetComponentsInChildren<Button>())
            if (button.Slot.GetComponent<ButtonValueCycle<int>>()?.TargetValue.Target == panner.ViewportIndex)
                custom = button;
        if (custom == null || custom.Slot.FindChild(OverlayName) != null) return;

        var cover = custom.Slot.AddSlot(OverlayName, persistent: false);
        Covers.Add(cover);
        cover.OrderOffset = long.MaxValue / 2;
        cover.AttachComponent<RectTransform>();
        cover.AttachComponent<IgnoreLayout>();
        var (coverButton, label) = RowVisual(cover, false, OfficialAssets.Graphics.Icons.Dash.Settings,
            (LocaleString)"Custom Search", RowColor);
        void UpdateLabel()
        {
            if (label.IsRemoved) return;
            string text = panner.ViewportIndex.Value == 0 ? "Custom Search" : "Back";
            if (label.Content.Value != text) label.Content.Value = text;
        }
        coverButton.LocalPressed += (_, _) => Guard.Run("the Custom Search button", () =>
        {
            panner.ViewportIndex.Value = panner.ViewportIndex.Value == 0 ? 1 : 0;
            UpdateLabel();
        });
        state.Refreshers.Add(UpdateLabel);
        UpdateLabel();
    }

    private static void AddValue<T>(DataPreset dataPreset, string variable, T value)
    {
        var slot = dataPreset.Slot;
        var target = slot.AttachComponent<DynamicValueVariable<T>>();
        target.VariableName.Value = variable;
        var entry = slot.AttachComponent<DataPresetValue<T>>();
        entry.TargetField.Target = target.Value;
        entry.PresetValue.Value = value;
        dataPreset.Entries.Add(entry);
    }

    // A folder bar: its own colour, bold label, folder icon on the left and an open/closed arrow on the right.
    private static Folder AddFolder(UIBuilder ui, State state, string name)
    {
        var (header, _) = Row(ui, "WorldsTabOverhaul - Folder " + name, RowHeight, OfficialAssets.Graphics.Icons.Dash.Folder,
            (LocaleString)("<b>" + name + "</b>"), FolderColor);

        var arrowRect = header.Slot.AddSlot("Arrow").AttachComponent<RectTransform>();
        arrowRect.AnchorMin.Value = new float2(1f, 0f);
        arrowRect.OffsetMin.Value = new float2(-32f, 0f);
        arrowRect.OffsetMax.Value = new float2(-8f, 0f);
        var arrow = arrowRect.Slot.AttachComponent<Text>();
        arrow.AutoSize = true;
        arrow.AutoSizeMax.Value = 20f;
        arrow.AutoSizeMin.Value = 8f;
        arrow.Color.Value = colorX.White.SetA(0.8f);
        arrow.HorizontalAlign.Value = TextHorizontalAlignment.Center;
        arrow.VerticalAlign.Value = TextVerticalAlignment.Middle;
        arrow.InteractionTarget.Value = false;

        var folder = new Folder(name, arrow);
        // Lit while closed if one of its buttons is the active one, so the current list is never "lost" in a folder.
        BindColor(state, header, () => !folder.Open && folder.Presets.Exists(IsCurrent), FolderColor, FolderLitColor);
        header.LocalPressed += (_, _) => Guard.Run("a Worlds list folder", () =>
        {
            bool open = !folder.Open;
            // One folder open at a time keeps the list within the panel's height.
            foreach (var other in state.Folders)
                if (other != folder && other.Open) SetOpen(other, false);
            SetOpen(folder, open);
            _openFolder = open ? folder.Name : null;
        });
        state.Folders.Add(folder);
        return folder;
    }

    // Each folder entry is a layout row holding an indented button, with a faint guide line in the indent.
    private static void AddToFolder(UIBuilder ui, Folder folder, Func<float, DataPreset?> build)
    {
        ui.Style.MinHeight = FolderRowHeight;
        ui.Style.PreferredHeight = FolderRowHeight;
        ui.Next("Folder row");
        var row = ui.Current;
        ui.Nest();

        var guide = row.AddSlot("Guide").AttachComponent<RectTransform>();
        guide.AnchorMin.Value = new float2(0f, -0.07f);
        guide.AnchorMax.Value = new float2(0f, 1.07f);
        guide.OffsetMin.Value = new float2(FolderIndent / 2f - 1f, 0f);
        guide.OffsetMax.Value = new float2(FolderIndent / 2f + 1f, 0f);
        guide.Slot.AttachComponent<Image>().Tint.Value = GuideColor;

        var holder = row.AddSlot("Holder").AttachComponent<RectTransform>();
        holder.OffsetMin.Value = new float2(FolderIndent, 0f);
        ui.NestInto(holder);
        ui.VerticalLayout(0f).ForceExpandHeight.Value = true;
        var dataPreset = build(FolderRowHeight);
        ui.NestOut();
        ui.NestOut();
        ui.NestOut();

        if (dataPreset == null)
        {
            row.Destroy();
            return;
        }
        folder.Rows.Add(row);
        folder.Presets.Add(dataPreset);
    }

    private static void SetOpen(Folder folder, bool open)
    {
        folder.Open = open;
        foreach (var row in folder.Rows)
            if (row.ActiveSelf != open) row.ActiveSelf = open;
        folder.Arrow.Content.Value = open ? "▼" : "▶";
    }
}
