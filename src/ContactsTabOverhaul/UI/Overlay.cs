using System;
using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// Panels laid over part of the Contacts dialog (notes, the gear panel).
//
// How it's placed: a new child of a column, stretched over part of it with anchors (0..1 of the parent's rect).
// UIX draws children in order, so a large OrderOffset draws it on top of the column's own content. Hiding it
// (ActiveSelf = false) shows that content again, untouched.
//
// Never put a scroll area (or any Mask) in a panel: masks work by stencilling, and an extra one drawn before the
// dialog's message list stops that list from drawing (seen with the bust icon, and again with the people list).
internal static class Overlay
{
    // The messages column: the closest slot that holds both the message list and the Send button. Finding it this
    // way instead of counting parents keeps working if the game wraps the layout in another slot.
    public static Slot MessagesColumn(ContactsDialog dialog) =>
        CommonAncestor(dialog._messagesScrollRect.Target.Slot, dialog._sendMessageButton.Target.Slot)
        ?? throw new InvalidOperationException("Could not find the messages column.");

    // Creates the panel (hidden-able root slot) and returns a builder nested inside its vertical layout.
    public static UIBuilder Create(Slot parent, string name, float2 anchorMin, float2 anchorMax, long order, out Slot root)
    {
        root = parent.AddSlot(name);
        var rect = root.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = anchorMin;
        rect.AnchorMax.Value = anchorMax;
        root.OrderOffset = order;

        var ui = new UIBuilder(root);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        // The same rounded dark panel the dialog uses for its own columns.
        var background = ui.Panel(RadiantUI_Constants.BG_COLOR);
        background.RectTransform.OffsetMin.Value = float2.One * 2f;
        background.RectTransform.OffsetMax.Value = float2.One * -2f;
        background.Sprite.Target = ui.Style.ButtonSprite;
        background.NineSliceSizing.Value = ui.Style.NineSliceSizing;
        // Rows keep their own heights (only rows marked flexible grow), and auto-sized text stays at a normal size.
        // Without this the layout stretches every row to share the panel's height and titles grow to fill them.
        ui.Style.ForceExpandHeight = false;
        ui.Style.TextAutoSizeMax = 24f;
        ui.VerticalLayout(6f, 8f);
        return ui;
    }

    // The closest slot that contains both a and b.
    private static Slot? CommonAncestor(Slot a, Slot b)
    {
        var above = new HashSet<Slot>();
        for (var s = a; s != null; s = s.Parent) above.Add(s);
        for (var s = b; s != null; s = s.Parent)
            if (above.Contains(s)) return s;
        return null;
    }
}
