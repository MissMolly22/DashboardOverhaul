using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// Small helpers for building an icon out of layered images inside a button (the contact icon's bust and badge).
//
// No UIX Mask is used on purpose. Masks work by stencilling, and the dialog's message and session lists are scroll
// areas that rely on that too; an extra mask in the action row stopped the message list from drawing.
internal static class Shapes
{
    // An empty, padded box inside `parent` (usually a button) to draw an icon into.
    public static Slot IconBox(Slot parent, string name)
    {
        var box = Box(parent, name, float2.Zero, float2.One);
        box.OffsetMin.Value = new float2(5f, 4f);
        box.OffsetMax.Value = new float2(-5f, -4f);
        return box.Slot;
    }

    public static RectTransform Box(Slot parent, string name, float2 min, float2 max)
    {
        var slot = parent.AddSlot(name);
        var rect = slot.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = min;
        rect.AnchorMax.Value = max;
        return rect;
    }

    public static Image Shape(Slot parent, string name, float2 min, float2 max, IAssetProvider<Sprite>? sprite, colorX tint)
    {
        var image = Box(parent, name, min, max).Slot.AttachComponent<Image>();
        image.Sprite.Target = sprite!;   // null = a plain rectangle
        image.Tint.Value = tint;
        return image;
    }
}
