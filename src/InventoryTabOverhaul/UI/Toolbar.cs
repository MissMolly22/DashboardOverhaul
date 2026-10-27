using System;
using System.Collections.Generic;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using SpecialItemType = FrooxEngine.InventoryBrowser.SpecialItemType;

namespace InventoryTabOverhaul.UI;

// The toolbar above the folder view. The game rebuilds its buttons whenever you select a different kind of item, so
// buttons come and go; this one is built once, in fixed sections, and buttons that don't apply are greyed out:
//
//   [Group Inventories]  [Save Item | Delete]  [Equip Avatar | Save Avatar | Open World | Favorite]
//   [Get resrec URL | Get resdb URL | Make Public | Make Private | Spawn Facet | Create Folder]
//
// Every button calls the game's own handler (InventoryBrowser.DeleteItem, Share, OnEquipAvatar, ...), so permissions
// and confirmations behave exactly as before. The game's code still expects its own seven button references to exist
// (it writes to them every frame), so they point at hidden stand-ins in a "Hidden engine buttons" slot. That slot is
// also where other mods' extra buttons end up (SpecialItemsLib adds its own to the first child of the button area), so
// they don't break the layout; the Favorite button covers SpecialItemsLib's items itself.
internal sealed class Toolbar
{
    private const string SinkName = "Hidden engine buttons";
    private const string BarName = "InventoryTabOverhaul Toolbar";

    private enum Act { Groups, Favorite, SaveItem, CreateFolder, Delete, Equip, SaveAvatar, OpenWorld, RecordUrl, AssetUrl, MakePublic, MakePrivate, SpawnFacet }

    private sealed class Tool
    {
        public Button Button = null!;
        public Image? Icon;
        public colorX IconTint;
        public string Label = "";
        public double FlashUntil;
        public string FlashText = "";
    }

    private readonly InventoryBrowser _browser;
    private readonly Dictionary<Act, Tool> _tools = new();
    private Slot _root = null!;
    private Slot _sink = null!;
    private Slot _bar = null!;

    private Toolbar(InventoryBrowser browser) => _browser = browser;

    public bool IsAlive => !_bar.IsRemoved && !_sink.IsRemoved;

    public static Toolbar Build(InventoryBrowser browser)
    {
        var toolbar = new Toolbar(browser);
        toolbar.BuildUi();
        return toolbar;
    }

    private void BuildUi()
    {
        _root = _browser._buttonsRoot.Target;
        _root.DestroyChildren();
        if (_root.GetComponent<VerticalLayout>() is { } layout)
        {
            layout.ForceExpandWidth.Value = true;
            layout.ForceExpandHeight.Value = true;
            layout.PaddingTop.Value = 4f;
            layout.PaddingBottom.Value = 4f;
        }

        _sink = _root.AddSlot(SinkName);
        _sink.AttachComponent<RectTransform>();
        _sink.ActiveSelf = false;
        _sink.OrderOffset = long.MinValue;
        var hidden = new UIBuilder(_sink);
        _browser._inventoriesButton.Target = hidden.Button("inventories");
        _browser._shareButton.Target = hidden.Button("share");
        _browser._unshareButton.Target = hidden.Button("unshare");
        _browser._copyLink.Target = hidden.Button("copy");
        _browser._deleteButton.Target = hidden.Button("delete");
        _browser._addCurrentAvatar.Target = hidden.Button("avatar");
        _browser._addNewButton.Target = hidden.Button("new");

        var ui = new UIBuilder(_root);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Style.FlexibleWidth = 1f;
        ui.Style.FlexibleHeight = 1f;
        _bar = ui.Empty(BarName);
        ui.NestInto(_bar);
        ui.HorizontalLayout(8f, 0f).ForceExpandWidth.Value = false;

        Section(ui, "Navigate", [[Act.Groups]]);
        Section(ui, "Files", [[Act.SaveItem, Act.Delete]]);
        Section(ui, "Use", [[Act.Equip, Act.OpenWorld], [Act.SaveAvatar, Act.Favorite]]);
        Section(ui, "Share", [[Act.RecordUrl, Act.AssetUrl], [Act.MakePublic, Act.MakePrivate], [Act.SpawnFacet, Act.CreateFolder]]);
    }

    // A section: a slightly lighter panel holding columns of up to two buttons each. Sections share the bar's width in
    // proportion to how many columns they have, so every button ends up the same size.
    private void Section(UIBuilder ui, string name, Act[][] columns)
    {
        Ui.Flexible(ui, columns.Length);
        ui.Style.FlexibleHeight = 1f;
        ui.Panel(Ui.SectionBackground).Slot.Name = name;
        ui.HorizontalLayout(4f, 4f);
        foreach (var column in columns)
        {
            Ui.Flexible(ui);
            ui.VerticalLayout(4f);
            foreach (var act in column) MakeButton(ui, act);
            if (column.Length == 1) ui.Empty("Spacer");   // a lone button stays half height, lined up with the rest
            ui.NestOut();
        }
        ui.NestOut();
        ui.NestOut();
    }

    private void MakeButton(UIBuilder ui, Act act)
    {
        var (icon, tint, label) = Look(act);
        Ui.Flexible(ui);
        ui.Style.FlexibleHeight = 1f;
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        var button = ui.Button(icon, (LocaleString)label);
        button.Slot.Name = label;
        button.Label.ParseRichText.Value = false;
        button.Label.AutoSizeMax.Value = 26f;   // one text size across the bar (short labels used to come out huge)
        var tool = new Tool { Button = button, Icon = Ui.IconOf(button), IconTint = tint, Label = label };
        if (tool.Icon != null) tool.Icon.Tint.Value = tint;
        DimWhenDisabled(button);
        if (act == Act.CreateFolder && tool.Icon != null)   // a yellow folder with a plus badge
            Ui.Overlay(tool.Icon.Slot, "Plus", new float2(0.5f, -0.1f), new float2(1.1f, 0.5f), OfficialAssets.Common.Icons.Plus, colorX.White);
        button.LocalPressed += (b, data) => Guard.Run("the " + label + " button", () => Press(act, tool, b, data));
        _tools[act] = tool;
    }

    private static readonly colorX DisabledText = new(0.42f, 0.44f, 0.48f, 0.55f);
    private static readonly colorX DisabledIcon = new(0.35f, 0.35f, 0.35f, 0.4f);

    // The background's disabled shade: a darker, more transparent version of its normal shade (the default disabled
    // colour is barely different from normal).
    private static void DimWhenDisabled(Button button)
    {
        foreach (var driver in button.ColorDrivers)
        {
            if (driver.ColorDrive.Target?.Parent is Component target && target.Slot != button.Slot) continue;
            var normal = driver.NormalColor.Value;
            driver.DisabledColor.Value = new colorX(normal.r * 0.45f, normal.g * 0.45f, normal.b * 0.45f, normal.a * 0.6f);
        }
    }

    private static (Uri Icon, colorX Tint, string Label) Look(Act act) => act switch
    {
        Act.Groups => (OfficialAssets.Graphics.Icons.Dash.HamburgerMenu, colorX.White, "Group Inventories"),
        Act.Favorite => (OfficialAssets.Graphics.Icons.Inspector.Pin, colorX.White, "Favorite"),   // the game's own orange pin
        Act.SaveItem => (OfficialAssets.Graphics.Icons.General.Save, colorX.White, "Save Item"),
        Act.CreateFolder => (Ui.FolderIcon, Ui.FolderYellow, "Create Folder"),
        Act.Delete => (OfficialAssets.Graphics.Icons.Inspector.Destroy, RadiantUI_Constants.Hero.RED, "Delete"),
        Act.Equip => (OfficialAssets.Graphics.Icons.Dash.Armature, colorX.White, "Equip Avatar"),
        Act.SaveAvatar => (OfficialAssets.Graphics.Icons.Dash.Login, colorX.White, "Save Avatar"),
        Act.OpenWorld => (OfficialAssets.Graphics.Icons.Dash.WorldUploader, colorX.White, "Open World"),
        Act.RecordUrl => (OfficialAssets.Graphics.Icons.General.Chainlink, colorX.White, "Get resrec URL"),
        Act.AssetUrl => (OfficialAssets.Graphics.Badges.Cheese, colorX.White, "Get resdb URL"),
        Act.MakePublic => (OfficialAssets.Graphics.Icons.Dash.Contacts, colorX.White, "Make Public"),
        Act.MakePrivate => (OfficialAssets.Graphics.Icons.Dash.FreeformDashOn, colorX.White, "Make Private"),
        Act.SpawnFacet => (OfficialAssets.Graphics.Icons.General.BoxOut, colorX.White, "Spawn Facet"),
        _ => throw new ArgumentOutOfRangeException(nameof(act)),
    };

    private void Press(Act act, Tool tool, IButton button, ButtonEventData data)
    {
        var b = _browser;
        if (!b.CanInteract(b.LocalUser)) return;
        switch (act)
        {
            case Act.Groups: b.ShowInventoryOwners(button, data); break;
            case Act.Favorite: Favorites.Toggle(b, button, data); break;
            case Act.SaveItem:
                var grabber = b.World.GetLocalUserGrabberWithItems(data.source?.Slot!) ?? b.World.GetLocalUserGrabberWithItems();
                if (grabber != null && b.CanWriteToCurrentDirectory) b.SaveItemFromGrabber(grabber);
                break;
            case Act.CreateFolder:
                if (b.CurrentDirectory?.CanWrite != true) break;
                var dialog = b.LocalUserSpace.AddSlot("Directory Create Dialog");
                dialog.AttachComponent<BrowserCreateDirectoryDialog>().Setup(b, b.CreateDirectory);
                dialog.PositionInFrontOfUser(float3.Backward, null, 0.6f);
                break;
            case Act.Delete: b.DeleteItem(button, data); break;
            case Act.Equip: b.OnEquipAvatar(button, data); break;
            case Act.SaveAvatar: b.AddCurrentAvatar(button, data); break;
            case Act.OpenWorld: b.OnOpenWorld(button, data); break;
            case Act.RecordUrl: Copy(tool, RecordOf(b.SelectedInventoryItem)?.GetUrl(b.Cloud.Platform)?.ToString()); break;
            case Act.AssetUrl: Copy(tool, b.SelectedInventoryItem?.Item?.AssetURI); break;
            case Act.MakePublic: b.Share(button, data); break;
            case Act.MakePrivate: b.Unshare(button, data); break;
            case Act.SpawnFacet: b.OnSpawnFacet(button, data); break;
        }
        Refresh();
    }

    private void Copy(Tool tool, string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        _browser.InputInterface.Clipboard?.SetText(text);
        tool.FlashText = "Copied!";
        tool.FlashUntil = _browser.Time.WorldTime + 1.5;
    }

    // A folder's record is its directory entry (or the link record, for a linked folder); an item's is itself.
    private static FrooxEngine.Store.Record? RecordOf(InventoryItemUI? item) => item?.Item ?? item?.Directory?.EntryRecord;

    // Moves anything another mod added to the button area into the hidden slot.
    public void SweepForeignButtons()
    {
        if (_root.ChildrenCount <= 2) return;
        foreach (var child in _root.Children.ToList())
            if (child != _sink && child != _bar) child.SetParent(_sink, false);
    }

    // Updates every button's enabled state and label from the current selection.
    public void Refresh()
    {
        var b = _browser;
        var selected = b.SelectedInventoryItem;
        var item = selected?.Item;
        var directory = selected?.Directory;
        var type = InventoryBrowser.ClassifyItem(selected!);
        bool canWrite = b.CurrentDirectory?.CanWrite ?? false;
        var favorite = Favorites.For(b, selected);
        bool ownedHere = item != null && (item.OwnerId == b.Cloud.Platform.GroupId || item.OwnerId == b.Cloud.CurrentUserID);

        Set(Act.Groups, b.Engine.Cloud.CurrentUser != null);
        Set(Act.Favorite, favorite != null, favorite is { } f ? (f.IsCurrent ? "Unfavorite " : "Favorite ") + f.Noun : null);
        Set(Act.SaveItem, canWrite && b.World.GetLocalUserGrabberWithItems() != null);
        Set(Act.CreateFolder, canWrite);
        Set(Act.Delete, canWrite && selected != null, selected != null && b._removeConfirm == selected ? "Confirm Delete" : null);
        Set(Act.Equip, type == SpecialItemType.Avatar);
        Set(Act.SaveAvatar, canWrite);
        Set(Act.OpenWorld, type == SpecialItemType.World);
        Set(Act.RecordUrl, RecordOf(selected) != null);
        Set(Act.AssetUrl, !string.IsNullOrEmpty(item?.AssetURI));
        Set(Act.MakePublic, directory != null);
        // The game's Make Private only acts on folders (InventoryBrowser.Unshare), so it's only offered for public ones.
        Set(Act.MakePrivate, directory?.EntryRecord?.IsPublic == true,
            selected != null && b._unpublishConfirm == selected ? "Confirm Private" : null);
        Set(Act.SpawnFacet, type == SpecialItemType.Facet && ownedHere);
    }

    private void Set(Act act, bool enabled, string? label = null)
    {
        if (!_tools.TryGetValue(act, out var tool)) return;
        Ui.SetEnabled(tool.Button, enabled);
        string text = _browser.Time.WorldTime < tool.FlashUntil ? tool.FlashText : label ?? tool.Label;
        Ui.SetText(tool.Button.Label, text);
        // Greyed out: the background darkens (DimWhenDisabled), and text and icon go to a flat, faint grey, so the
        // icon's own colours (the orange pin, the cheese) don't make an unusable button look active.
        Ui.SetColor(tool.Button.Label, enabled ? Ui.TextColor : DisabledText);
        Ui.SetTint(tool.Icon, enabled ? tool.IconTint : DisabledIcon);
    }

    // Removes our toolbar and lets the game build its own again (when the mod switches itself off).
    public void Remove()
    {
        if (!_root.IsRemoved) _root.DestroyChildren();
        _browser._inventoriesButton.Target = null!;
        _browser._lastSpecialItemType.Value = SpecialItemType.None;
        _browser.OnItemSelected(null!, _browser.SelectedItem.Target);
    }
}
