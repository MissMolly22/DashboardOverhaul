using Elements.Core;
using FrooxEngine.UIX;

namespace WorldsTabOverhaul;

internal static class ButtonTint
{
    private static readonly colorX Normal = colorX.White;
    private static readonly colorX Hover = new(1.35f, 1.35f, 1.35f, 1f);
    private static readonly colorX Press = new(1.7f, 1.7f, 1.7f, 1f);

    // A Button attached to an Image copies the image's tint into its colour driver's NormalColor and then multiplies
    // that by BaseColor, so a tinted background ends up with its colour squared (a dark grey turns almost black, and
    // alpha is squared too). Resetting the driver to neutral factors makes BaseColor the colour that's actually drawn,
    // with hover and press as brighter shades of it.
    public static void UseBaseColor(Button button, colorX baseColor)
    {
        foreach (var driver in button.ColorDrivers)
        {
            if (driver.TintColorMode.Value == InteractionElement.ColorMode.Direct) continue;
            driver.TintColorMode.Value = InteractionElement.ColorMode.Explicit;
            driver.NormalColor.Value = Normal;
            driver.HighlightColor.Value = Hover;
            driver.PressColor.Value = Press;
        }
        button.BaseColor.Value = baseColor;
    }
}
