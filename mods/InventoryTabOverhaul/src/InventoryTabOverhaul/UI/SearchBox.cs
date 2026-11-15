using System;
using System.Collections.Generic;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace InventoryTabOverhaul.UI;

// The Search section at the top of the right panel:
//
//   🔍 Search
//   [ type to search…                  ] [✕]
//   [This folder] [Subfolders too] [Everywhere]
//   [Filters: All ▾]
//      Folders  Avatars  Worlds          (shown when Filters is open; any number can be on;
//      Facets   Tools    Gadgets          none on = everything)
//      Photos   Textures Audio
//      Video    Other    Clear
//   12 found
//
// Built once and then only updated in place (Refresh), so the text box keeps its focus while you type; the rest of
// the panel below is rebuilt freely.
internal sealed class SearchBox
{
    private const float Row = 32f;
    private const float ChipRow = 28f;
    private const float Spacing = 3f;

    private readonly Search _search;
    private readonly Slot _root;
    private readonly LayoutElement _size;
    private TextField _field = null!;
    private readonly Dictionary<Scope, Button> _scopes = new();
    private readonly Dictionary<string, Button> _chips = new();
    private Button _filterToggle = null!;
    private Slot _chipArea = null!;
    private Text _status = null!;
    private bool _chipsOpen;

    private SearchBox(Search search, Slot root)
    {
        _search = search;
        _root = root;
        _size = root.GetComponent<LayoutElement>() ?? root.AttachComponent<LayoutElement>();
    }

    public static SearchBox Build(Slot root, Search search)
    {
        var box = new SearchBox(search, root);
        box.BuildUi();
        box.Refresh(force: true);
        return box;
    }

    private void BuildUi()
    {
        var ui = new UIBuilder(_root);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.VerticalLayout(Spacing, 0f, Alignment.TopLeft).ForceExpandHeight.Value = false;
        Height(ui, Row);

        // Header
        ui.HorizontalLayout(4f, 0f).ForceExpandWidth.Value = false;
        Ui.Fixed(ui, 24f);
        ui.Image(OfficialAssets.Graphics.Icons.Dash.MagnifyingGlass, Ui.LinkText).PreserveAspect.Value = true;
        Ui.Flexible(ui);
        ui.Text((LocaleString)"<b>Search</b>", bestFit: true, Alignment.MiddleLeft).Color.Value = Ui.LinkText;
        ui.NestOut();

        // Text box + clear
        ui.HorizontalLayout(3f, 0f).ForceExpandWidth.Value = false;
        Ui.Flexible(ui);
        _field = ui.TextField(_search.Query, parseRTF: false, promptText: (LocaleString)"Type to search…");
        _field.Editor.Target.LocalEditingChanged += e => Guard.Run("typing a search", () => _search.SetQuery(e.TargetString ?? ""));
        _field.Editor.Target.LocalEditingFinished += e => Guard.Run("typing a search", () =>
        {
            _search.SetQuery(e.TargetString ?? "");
            _search.Commit();
        });
        Ui.Fixed(ui, Row);
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var clear = ui.Button((LocaleString)"✕");
        Ui.UseBaseColor(clear, Ui.RowColor);
        clear.Label.Color.Value = Ui.DimText;
        clear.LocalPressed += (_, _) => Guard.Run("clearing the search", () =>
        {
            _field.TargetString = "";
            _search.SetQuery("");
            _search.Run();
        });
        ui.NestOut();

        // Scope
        Ui.Flexible(ui);
        ui.HorizontalLayout(3f, 0f);
        foreach (var (scope, label) in new[] { (Scope.ThisFolder, "This folder"), (Scope.Subfolders, "Subfolders too"), (Scope.Everywhere, "Everywhere") })
        {
            Ui.Flexible(ui);
            var button = ui.Button((LocaleString)label);
            Ui.UseBaseColor(button, Ui.RowColor);
            button.Label.AutoSizeMax.Value = 18f;
            button.LocalPressed += (_, _) => Guard.Run("choosing where to search", () => _search.SetScope(scope));
            _scopes[scope] = button;
        }
        ui.NestOut();

        // Filters toggle
        Ui.Flexible(ui);
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        _filterToggle = ui.Button((LocaleString)"Filters");
        Ui.UseBaseColor(_filterToggle, Ui.RowColor);
        _filterToggle.Label.AutoSizeMax.Value = 20f;
        _filterToggle.LocalPressed += (_, _) => Guard.Run("the filters", () =>
        {
            _chipsOpen = !_chipsOpen;
            Refresh(force: true);
        });

        // Chips, three to a row; the last cell is "Clear"
        ui.Style.MinHeight = -1f;
        ui.Style.PreferredHeight = -1f;
        _chipArea = ui.VerticalLayout(Spacing, 0f, Alignment.TopLeft).Slot;
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        Height(ui, ChipRow);
        var cells = Search.Chips.Select(c => c.Label).Append(null).ToList();
        for (int i = 0; i < cells.Count; i += 3)
        {
            ui.HorizontalLayout(3f, 0f);
            foreach (var label in cells.Skip(i).Take(3))
            {
                Ui.Flexible(ui);
                var chip = ui.Button((LocaleString)(label ?? "Clear"));
                Ui.UseBaseColor(chip, label == null ? Ui.Hex("#2a2026") : Ui.RowColor);
                chip.Label.AutoSizeMax.Value = 18f;
                if (label == null) chip.LocalPressed += (_, _) => Guard.Run("the filters", _search.ClearFilters);
                else
                {
                    chip.LocalPressed += (_, _) => Guard.Run("the filters", () => _search.ToggleFilter(label));
                    _chips[label] = chip;
                }
            }
            ui.NestOut();
        }
        ui.NestOut();

        // Status
        Height(ui, 24f);
        _status = ui.Text((LocaleString)"", bestFit: true, Alignment.MiddleLeft);
        _status.Color.Value = Ui.DimText;
        _status.AutoSizeMax.Value = 18f;
    }

    // Brings the box in line with the search (scope highlight, chip highlights, status, text after a reset).
    public void Refresh(bool force = false)
    {
        if (!force && !_search.Dirty) return;
        _search.Dirty = false;
        if (_field.IsRemoved) return;

        if (_search.Query.Length == 0 && !string.IsNullOrEmpty(_field.TargetString)) _field.TargetString = "";
        foreach (var (scope, button) in _scopes) SetBase(button, scope == _search.Scope ? Ui.RowActive : Ui.RowColor);
        foreach (var (label, chip) in _chips) SetBase(chip, _search.Filters.Contains(label) ? Ui.RowActive : Ui.RowColor);

        var on = Search.Chips.Select(c => c.Label).Where(_search.Filters.Contains).ToList();
        string summary = on.Count == 0 ? "All" : on.Count <= 2 ? string.Join(", ", on) : $"{on.Count} types";
        Ui.SetText(_filterToggle.Label, $"  Filters: {summary}   {(_chipsOpen ? "▴" : "▾")}");
        SetBase(_filterToggle, on.Count > 0 ? Ui.RowActive : Ui.RowColor);

        Ui.SetActive(_chipArea, _chipsOpen);
        Ui.SetText(_status, _search.Status);

        int chipRows = (Search.Chips.Count + 1 + 2) / 3;
        float height = Row * 4 + 24f + Spacing * 4
                       + (_chipsOpen ? chipRows * ChipRow + (chipRows - 1) * Spacing + Spacing : 0f);
        if (_size.MinHeight.Value != height) _size.MinHeight.Value = height;
        if (_size.PreferredHeight.Value != height) _size.PreferredHeight.Value = height;
    }

    private static void SetBase(Button button, colorX color)
    {
        if (button.BaseColor.Value != color) button.BaseColor.Value = color;
    }

    private static void Height(UIBuilder ui, float height)
    {
        ui.Style.MinHeight = height;
        ui.Style.PreferredHeight = height;
        ui.Style.FlexibleHeight = -1f;
    }
}
