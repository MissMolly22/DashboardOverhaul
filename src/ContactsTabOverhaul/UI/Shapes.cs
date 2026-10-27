using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// Small icons drawn from plain shapes (circle sprites and rectangles) for icons the game's icon set doesn't have:
// a recolourable person bust and a push-pin. Every part is tinted the same colour, so the whole icon recolours.
//
// No Mask is used on purpose. UIX masks work by stencilling, and the dialog's message and session lists are scroll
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

    // Head and shoulders, in the left two-thirds of the box (the right third is left for a badge).
    public static void Bust(Slot box, IAssetProvider<Sprite> circle, colorX color)
    {
        Shape(box, "Head", new float2(0.18f, 0.50f), new float2(0.54f, 0.92f), circle, color);
        // Shoulders: a circle's top half joined to a rectangle, giving round shoulders and a flat base.
        Shape(box, "Shoulders Top", new float2(0.04f, 0.04f), new float2(0.68f, 0.46f), circle, color);
        Shape(box, "Shoulders Base", new float2(0.04f, 0.04f), new float2(0.68f, 0.25f), null, color);
    }

    // An upright push-pin: round cap, body, wide collar and a thin needle.
    public static void PushPin(Slot box, IAssetProvider<Sprite> circle, colorX color)
    {
        Shape(box, "Cap", new float2(0.24f, 0.70f), new float2(0.76f, 0.96f), circle, color);
        Shape(box, "Body", new float2(0.38f, 0.46f), new float2(0.62f, 0.80f), null, color);
        Shape(box, "Collar", new float2(0.18f, 0.36f), new float2(0.82f, 0.50f), circle, color);
        Shape(box, "Needle", new float2(0.47f, 0.02f), new float2(0.53f, 0.40f), null, color);
    }

    public static void Recolor(Slot box, colorX color)
    {
        foreach (var image in box.GetComponentsInChildren<Image>()) image.Tint.Value = color;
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
