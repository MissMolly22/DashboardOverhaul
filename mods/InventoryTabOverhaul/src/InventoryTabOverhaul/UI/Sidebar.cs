using System;
using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using InventoryTabOverhaul.Storage;

namespace InventoryTabOverhaul.UI;

// The strip on the left of the folder view:
//
//   ★ Pinned                 your pinned folders (✕ unpins); pages of PinnedPageSize with ◀ ▶ when there are more
//   ◷ Recent         Clear   recently visited folders, newest first (optional: show_recent)
//
// It sits beside the folder view rather than inside it: the folder view's rectangle is narrowed from the left by the
// sidebar's width, and the sidebar fills the gap. The game builds the Inventory screen fresh every session (its
// slots aren't saved), so nothing here is permanent; Remove puts the original rectangle back.
//
// No scroll area on purpose: UIX scroll areas use stencil masks, and an extra mask beside another scrolling list has
// stopped that list drawing before (ContactsTabOverhaul). Long pin lists page instead.
internal sealed class Sidebar
{
    private const string Name = "InventoryTabOverhaul Sidebar";
    private const int PinnedPageSize = 9;
    private const float RowHeight = 34f;
    private const float Gap = 6f;

    private readonly InventoryBrowser _browser;
    private readonly RectTransform _content;
    private readonly float2 _contentOffsetMin;
    private readonly Slot _slot;
    private int _pinnedPage;

    public bool IsAlive => !_slot.IsRemoved && !_content.IsRemoved;

    private Sidebar(InventoryBrowser browser, RectTransform content, Slot slot)
    {
        _browser = browser;
        _content = content;
        _contentOffsetMin = content.OffsetMin.Value;
        _slot = slot;
    }

    public static Sidebar Create(InventoryBrowser browser, float width)
    {
        var content = browser._swapper.Target.Slot.GetComponent<RectTransform>()
                      ?? throw new InvalidOperationException("The folder view has no RectTransform.");
        var slot = content.Slot.Parent.AddSlot(Name);
        slot.PersistentSelf = false;
        var rect = slot.AttachComponent<RectTransform>();
        // Same vertical extent as the folder view, pinned to its left edge.
        rect.AnchorMin.Value = new float2(0f, content.AnchorMin.Value.y);
        rect.AnchorMax.Value = new float2(0f, content.AnchorMax.Value.y);
        rect.OffsetMin.Value = new float2(content.OffsetMin.Value.x, content.OffsetMin.Value.y);
        rect.OffsetMax.Value = new float2(content.OffsetMin.Value.x + width, content.OffsetMax.Value.y);

        var sidebar = new Sidebar(browser, content, slot);
        content.OffsetMin.Value = new float2(sidebar._contentOffsetMin.x + width + Gap, sidebar._contentOffsetMin.y);
        sidebar.Rebuild();
        return sidebar;
    }

    public void Remove()
    {
        if (!_slot.IsRemoved) _slot.Destroy();
        if (!_content.IsRemoved) _content.OffsetMin.Value = _contentOffsetMin;
    }

    public void Rebuild()
    {
        _slot.DestroyChildren();
        var ui = new UIBuilder(_slot);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Panel(Ui.SidebarBackground);
        var list = ui.VerticalLayout(3f, 6f, Alignment.TopLeft);
        list.ForceExpandHeight.Value = false;
        ui.Style.MinHeight = RowHeight;
        ui.Style.PreferredHeight = RowHeight;
        ui.Style.FlexibleHeight = -1f;

        var current = BrowserPatches.PlaceOf(_browser.CurrentDirectory);

        // Pinned
        var pinned = Places.Pinned;
        int pages = Math.Max(1, (pinned.Count + PinnedPageSize - 1) / PinnedPageSize);
        _pinnedPage = Math.Clamp(_pinnedPage, 0, pages - 1);
        Header(ui, OfficialAssets.Common.Icons.Star, Ui.PinYellow, "Pinned", pages > 1 ? $"{_pinnedPage + 1}/{pages}" : null,
            pages > 1 ? () => { _pinnedPage = (_pinnedPage + 1) % pages; Rebuild(); } : null);
        if (pinned.Count == 0) Hint(ui, "Use ☆ Pin folder in the path bar to pin the folder you're in.");
        for (int i = _pinnedPage * PinnedPageSize; i < Math.Min(pinned.Count, (_pinnedPage + 1) * PinnedPageSize); i++)
        {
            var place = pinned[i];
            Row(ui, place, current, () => Places.Unpin(place));
        }

        // Recent
        if (InventoryTabOverhaul.Config?.GetValue(InventoryTabOverhaul.ShowRecent) ?? true)
        {
            ui.Style.MinHeight = 8f;
            ui.Style.PreferredHeight = 8f;
            ui.Empty("Gap");
            ui.Style.MinHeight = RowHeight;
            ui.Style.PreferredHeight = RowHeight;
            Header(ui, OfficialAssets.Common.Icons.Timer, Ui.LinkText, "Recent", Places.Recent.Count > 0 ? "Clear" : null,
                Places.Recent.Count > 0 ? Places.ClearRecent : null);
            if (Places.Recent.Count == 0) Hint(ui, "Folders you open show up here.");
            foreach (var place in Places.Recent) Row(ui, place, current, null);
        }
    }

    private static void Header(UIBuilder ui, Uri icon, colorX tint, string title, string? action, Action? onAction)
    {
        ui.HorizontalLayout(4f, 0f).ForceExpandWidth.Value = false;
        Ui.Fixed(ui, 24f);
        var image = ui.Image(icon, tint);
        image.PreserveAspect.Value = true;
        Ui.Flexible(ui);
        var text = ui.Text((LocaleString)$"<b>{title}</b>", bestFit: true, Alignment.MiddleLeft);
        text.Color.Value = tint;
        if (action != null)
        {
            Ui.Fixed(ui, 64f);
            ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
            var button = ui.Button((LocaleString)action);
            Ui.UseBaseColor(button, Ui.RowColor);
            if (onAction != null) button.LocalPressed += (_, _) => Guard.Run("the sidebar", onAction);
        }
        ui.NestOut();
    }

    private static void Hint(UIBuilder ui, string text)
    {
        ui.Style.MinHeight = RowHeight * 1.4f;
        ui.Style.PreferredHeight = RowHeight * 1.4f;
        var hint = ui.Text((LocaleString)$"<i>{text}</i>", bestFit: true, Alignment.MiddleLeft);
        hint.Color.Value = Ui.DimText;
        ui.Style.MinHeight = RowHeight;
        ui.Style.PreferredHeight = RowHeight;
    }

    // A folder row: folder icon + name (opens it), and for pins a ✕ that unpins.
    private void Row(UIBuilder ui, Place place, Place? current, Action? unpin)
    {
        bool here = current != null && current.SameAs(place);
        ui.HorizontalLayout(3f, 0f).ForceExpandWidth.Value = false;

        Ui.Flexible(ui);
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        var button = ui.Button(Ui.FolderIcon, (LocaleString)Label(place));
        Ui.UseBaseColor(button, here ? Ui.RowActive : Ui.RowColor);
        if (Ui.IconOf(button) is { } icon)
        {
            icon.Tint.Value = Ui.FolderYellow;
            // The icon+text button gives the icon a third of the width; keep it a small square at the left instead.
            var iconRect = icon.RectTransform;
            iconRect.AnchorMax.Value = new float2(0f, 1f);
            iconRect.OffsetMin.Value = new float2(6f, 5f);
            iconRect.OffsetMax.Value = new float2(28f, -5f);
            icon.PreserveAspect.Value = true;
            var labelRect = button.Label.RectTransform;
            labelRect.AnchorMin.Value = new float2(0f, 0f);
            labelRect.OffsetMin.Value = new float2(34f, 0f);
        }
        button.LocalPressed += (_, _) => Guard.Run("opening a sidebar folder", () => BrowserPatches.OpenPlace(_browser, place));
        Dragging.RegisterTarget(button.Slot, place.OwnerId, () => BrowserPatches.ResolvePlace(_browser, place));   // drop items here in edit mode

        if (unpin != null)
        {
            Ui.Fixed(ui, RowHeight);
            ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
            var remove = ui.Button((LocaleString)"✕");
            Ui.UseBaseColor(remove, Ui.RowColor);
            remove.Label.Color.Value = Ui.DimText;
            remove.LocalPressed += (_, _) => Guard.Run("unpinning a folder", unpin);
        }
        ui.NestOut();
    }

    // The folder's name, plus the group's name for folders in a group inventory.
    private string Label(Place place)
    {
        if (place.OwnerId == _browser.Cloud.CurrentUserID) return place.Name;
        foreach (var membership in _browser.Cloud.Groups.CurrentUserMemberships)
            if (membership.GroupId == place.OwnerId) return $"{place.Name} <size=70%><color=#7d8494>· {membership.GroupName}</color></size>";
        return place.Name;
    }
}
