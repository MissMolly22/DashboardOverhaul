using System;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace InventoryTabOverhaul.UI;

// Shared colours, icons and small UIX helpers.
//
// Resonite's sync fields fire change events on every write, even when the value is the same, so the Set* helpers only
// write when something actually changed (the toolbar refreshes several times a second).
internal static class Ui
{
    public static readonly colorX SectionBackground = Hex("#1b1e25");
    public static readonly colorX SidebarBackground = Hex("#14161b");
    public static readonly colorX PathBackground = Hex("#101217");
    public static readonly colorX PathSegment = Hex("#1f232c");
    public static readonly colorX PathCurrent = Hex("#2d3a5c");
    public static readonly colorX LinkText = Hex("#9fb8e8");
    public static readonly colorX DimText = Hex("#7d8494");
    public static readonly colorX RowColor = Hex("#232733");
    public static readonly colorX RowActive = Hex("#3b4d80");
    public static readonly colorX FolderYellow = Hex("#f2c94c");
    public static readonly colorX PinYellow = Hex("#ffd75e");
    public static readonly colorX TextColor = RadiantUI_Constants.TEXT_COLOR;

    // From Resonite's white icon set (resdb:/// is the public asset store, so these load for everyone).
    public static readonly Uri FolderIcon = new("resdb:///c8628c05dc2c5a047d90455da53ada83d3d4a2279662efbe156e2147f893f5b0.png");

    public static colorX Hex(string hex) => colorX.FromHexCode(hex);

    public static void SetText(Text? text, string value)
    {
        if (text is { IsRemoved: false } && text.Content.Value != value) text.Content.Value = value;
    }

    public static void SetColor(Text? text, colorX color)
    {
        if (text is { IsRemoved: false } && text.Color.Value != color) text.Color.Value = color;
    }

    public static void SetTint(Image? image, colorX color)
    {
        if (image is { IsRemoved: false } && image.Tint.Value != color) image.Tint.Value = color;
    }

    public static void SetEnabled(Button? button, bool enabled)
    {
        if (button is { IsRemoved: false } && button.Enabled != enabled) button.Enabled = enabled;
    }

    public static void SetActive(Slot? slot, bool active)
    {
        if (slot is { IsRemoved: false } && slot.ActiveSelf != active) slot.ActiveSelf = active;
    }

    // A Button attached to a tinted Image copies the tint into its colour driver's NormalColor and multiplies that by
    // BaseColor, so the colour comes out squared (dark greys turn almost black). Resetting the drivers to neutral
    // factors makes BaseColor the colour that's actually drawn, with hover and press as brighter shades of it.
    public static void UseBaseColor(Button button, colorX baseColor)
    {
        foreach (var driver in button.ColorDrivers)
        {
            if (driver.TintColorMode.Value == InteractionElement.ColorMode.Direct) continue;
            // Icon buttons also drive the icon's tint; leave that one alone so icons keep their own colour.
            if (driver.ColorDrive.Target?.Parent is Component target && target.Slot != button.Slot) continue;
            driver.TintColorMode.Value = InteractionElement.ColorMode.Explicit;
            driver.NormalColor.Value = colorX.White;
            driver.HighlightColor.Value = new colorX(1.35f, 1.35f, 1.35f, 1f);
            driver.PressColor.Value = new colorX(1.7f, 1.7f, 1.7f, 1f);
            driver.DisabledColor.Value = new colorX(0.6f, 0.6f, 0.6f, 0.6f);
        }
        button.BaseColor.Value = baseColor;
    }

    // The icon image of a button made with UIBuilder.Button(icon, text): the first Image below the button's own slot.
    public static Image? IconOf(Button button)
    {
        foreach (var image in button.Slot.GetComponentsInChildren<Image>())
            if (image.Slot != button.Slot) return image;
        return null;
    }

    // An image laid over part of `parent` (anchors are fractions of the parent's rectangle).
    public static Image Overlay(Slot parent, string name, float2 min, float2 max, Uri sprite, colorX tint)
    {
        var slot = parent.AddSlot(name);
        var rect = slot.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = min;
        rect.AnchorMax.Value = max;
        var image = slot.AttachComponent<Image>();
        image.Sprite.Target = slot.AttachSprite(sprite);
        image.Tint.Value = tint;
        image.PreserveAspect.Value = true;
        return image;
    }

    // Makes the element size itself to its content horizontally (like the game's own path buttons).
    public static void HugContent(Slot slot, float horizontalPadding)
    {
        var hug = slot.AttachComponent<OverlappingLayout>();
        hug.PaddingLeft.Value = horizontalPadding;
        hug.PaddingRight.Value = horizontalPadding;
        hug.PaddingTop.Value = 4f;
        hug.PaddingBottom.Value = 4f;
    }

    public static void Fixed(UIBuilder ui, float width)
    {
        ui.Style.MinWidth = width;
        ui.Style.PreferredWidth = width;
        ui.Style.FlexibleWidth = -1f;
    }

    public static void Flexible(UIBuilder ui, float weight = 1f)
    {
        ui.Style.MinWidth = -1f;
        ui.Style.PreferredWidth = -1f;
        ui.Style.FlexibleWidth = weight;
    }
}
