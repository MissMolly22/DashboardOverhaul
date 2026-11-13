using System;
using ContactsTabOverhaul.Model;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// The toolbar at the top of the contact list: [unread messages] [search] [collapse all] [new folder], left-aligned.
//
//   unread       shows only contacts with unread messages; a red badge counts all your unread messages. Each contact
//                drops out of the view once their messages are read, and the view ends by itself when none are left.
//   search       shows or hides the dialog's search box (hidden by default; hiding it clears the search).
//   collapse all eye: collapsed folders still show online people (normal). Eye crossed: every folder shows only its
//                header; clicking a header opens just that folder until the mode is switched (see ListLayout).
//   new folder   creates a folder and opens its editor so it can be renamed.
internal static partial class ListLayout
{
    private const float ToolbarIconWidth = 40f;

    private static readonly Uri FolderIcon = new("resdb:///c8628c05dc2c5a047d90455da53ada83d3d4a2279662efbe156e2147f893f5b0.png");
    private static readonly Uri EnvelopeIcon = new("resdb:///74dc8ddebed704c7078b734d6e021e5d6de292ca333ddca174b73b460b29ccaa.png");
    private static readonly Uri MagnifierIcon = new("resdb:///8037df4e0c1351d7d5de3763dd831958648d0851f9eca3f45869a81f22a642a6.png");
    private static readonly Uri EyeCrossedIcon = new("resdb:///128a561022077fae72fec3d77075bcfbd15a8e5d4ed28757542886887aaf0bf1.png");

    // Eye: collapsed folders still show their online people. Eye crossed: "collapse all" (headers only).
    private static Uri CollapseIconFor(bool collapseAll) => collapseAll ? EyeCrossedIcon : OfficialAssets.Common.Icons.Eye;

    private sealed class ToolbarState
    {
        public bool UnreadOnly;
        public Image? UnreadIcon;
        public Slot? UnreadBadge;
        public Text? UnreadCount;
        public Image? SearchIcon;
        public Image? CollapseIcon;
        public bool? CollapseIconShowsAll;   // which of the two icons is showing
        // The search box's strip at the top of the list column, and the list area below it.
        public Slot? SearchHeader;
        public RectTransform? ListArea;
        public float2 ListAreaTop;
        public bool SearchShown = true;
    }

    private static Slot BuildToolbar(ContactsDialog dialog, State state, FolderBook book, Slot listRoot)
    {
        var bar = state.Bar;
        var ui = Rows.Begin(listRoot, "ContactsTabOverhaul Toolbar", RadiantUI_Constants.BG_COLOR, out var row);

        var (unread, unreadIcon) = Rows.IconButton(ui, EnvelopeIcon, ToolbarIconWidth, () =>
        {
            bar.UnreadOnly = !bar.UnreadOnly;
            dialog.sortList = true;
        });
        bar.UnreadIcon = unreadIcon;
        bar.UnreadBadge = Badge(unread.Slot, "Unread Count", RadiantUI_Constants.Hero.RED, bottom: false);
        var count = Shapes.Box(bar.UnreadBadge, "Count", float2.Zero, float2.One).Slot.AttachComponent<Text>();
        count.Content.Value = "";
        count.Align = Alignment.MiddleCenter;
        count.Color.Value = colorX.White;
        count.AutoSize = true;
        count.AutoSizeMin.Value = 4f;
        count.AutoSizeMax.Value = 64f;
        bar.UnreadCount = count;
        bar.UnreadBadge.ActiveSelf = false;

        var (_, searchIcon) = Rows.IconButton(ui, MagnifierIcon, ToolbarIconWidth, () =>
        {
            SetSearchShown(dialog, state, !bar.SearchShown);
            dialog.sortList = true;
        });
        bar.SearchIcon = searchIcon;

        var (_, collapseIcon) = Rows.IconButton(ui, CollapseIconFor(book.CollapseAll), ToolbarIconWidth, () =>
        {
            book.CollapseAll = !book.CollapseAll;
            state.Peeked.Clear();   // folders opened during "collapse all" fold up again
            dialog.sortList = true;
        });
        bar.CollapseIcon = collapseIcon;

        var (newFolder, _) = Rows.IconButton(ui, FolderIcon, ToolbarIconWidth, () =>
        {
            var folder = book.Create(NewFolderName);
            state.EditingFolderId = folder.Id;   // open its editor so it can be renamed straight away
            dialog.sortList = true;
        });
        var plus = Badge(newFolder.Slot, "Plus", RadiantUI_Constants.BUTTON_COLOR, bottom: true);
        Shapes.Shape(plus, "Plus Icon", new float2(0.18f, 0.18f), new float2(0.82f, 0.82f),
            plus.AttachSprite(OfficialAssets.Common.Icons.Plus), colorX.White);

        Rows.Spacer(ui);
        SetSearchShown(dialog, state, false);   // hidden by default
        return row;
    }

    // A small circle in a corner of a toolbar button, for a "+" or a count.
    private static Slot Badge(Slot button, string name, colorX color, bool bottom)
    {
        var badge = Shapes.Shape(button, name, new float2(0.52f, bottom ? 0f : 0.5f), new float2(1f, bottom ? 0.5f : 1f),
            UIBuilder.GetCircleSprite(button.World), color);
        badge.PreserveAspect.Value = true;
        return badge.Slot;
    }

    // Called on every sort: refresh the unread badge and button, and end the unread view when nothing is unread.
    private static void UpdateToolbar(ContactsDialog dialog, State state, bool anyUnreadContacts)
    {
        var bar = state.Bar;
        if (bar.UnreadOnly && !anyUnreadContacts) bar.UnreadOnly = false;
        // Unanswered contact requests count as one unread message each, as on their rows.
        int total = dialog.Cloud.Messages.TotalUnreadCount;
        foreach (var item in dialog._contactItems.Values)
            if (!item.IsRemoved && IsIncomingRequest(item.Contact)) total++;
        if (bar.UnreadBadge is { IsRemoved: false })
        {
            if (bar.UnreadBadge.ActiveSelf != total > 0) bar.UnreadBadge.ActiveSelf = total > 0;
            if (bar.UnreadCount != null) SetText(bar.UnreadCount, total > 99 ? "99+" : total.ToString());
        }
        SetTint(bar.UnreadIcon, bar.UnreadOnly ? RadiantUI_Constants.Hero.CYAN : colorX.White);
        SetTint(bar.SearchIcon, bar.SearchShown ? RadiantUI_Constants.Hero.CYAN : colorX.White);

        // Swap the collapse icon's picture when the mode changes (the icon's texture sits on the icon's own slot).
        if (state.OwnerId is { } owner && bar.CollapseIcon is { IsRemoved: false } icon)
        {
            bool all = FolderBook.For(owner).CollapseAll;
            if (bar.CollapseIconShowsAll != all && icon.Slot.GetComponent<StaticTexture2D>() is { } texture)
            {
                texture.URL.Value = CollapseIconFor(all);
                bar.CollapseIconShowsAll = all;
            }
        }
    }

    // The search box sits in a fixed-height strip above the list (UIBuilder.HorizontalHeader): the strip is anchored
    // to the top and the list area's top edge is pulled down by the strip's height. Hiding the box hides the strip
    // and lets the list area reach the top; showing it puts the original offset back.
    private static void SetSearchShown(ContactsDialog dialog, State state, bool shown)
    {
        var bar = state.Bar;
        if (bar.SearchHeader == null || bar.ListArea == null)
        {
            var header = dialog._searchBar.Target.Slot.Parent;
            Slot? area = dialog._listRoot.Target;
            while (area != null && area.Parent != header.Parent) area = area.Parent;
            if (area?.GetComponent<RectTransform>() is not { } rect) throw new InvalidOperationException("Could not find the list area.");
            bar.SearchHeader = header;
            bar.ListArea = rect;
            bar.ListAreaTop = rect.OffsetMax.Value;
        }
        if (!shown && !string.IsNullOrEmpty(dialog._searchBar.Target.TargetString)) ClearSearch(dialog, state);
        bar.SearchShown = shown;
        if (bar.SearchHeader.ActiveSelf != shown) bar.SearchHeader.ActiveSelf = shown;
        var top = shown ? bar.ListAreaTop : new float2(bar.ListAreaTop.x, 0f);
        if (bar.ListArea.OffsetMax.Value != top) bar.ListArea.OffsetMax.Value = top;
    }

    // Empties the search box and does what the engine does when the text changes (see DialogPatches).
    private static void ClearSearch(ContactsDialog dialog, State state)
    {
        foreach (var result in dialog._searchResultItems) result.Slot.Destroy();
        dialog._searchResultItems.Clear();
        dialog._searchBar.Target.TargetString = null!;   // what the engine sets for an empty box
        ApplyVisibility(dialog, state);
    }

    // Puts the search box back; used when the mod switches itself off.
    private static void RestoreSearch(ContactsDialog dialog, State state)
    {
        if (state.Bar.SearchHeader != null) SetSearchShown(dialog, state, true);
    }

    private static void SetTint(Image? image, colorX color)
    {
        if (image is { IsRemoved: false } && image.Tint.Value != color) image.Tint.Value = color;
    }
}
