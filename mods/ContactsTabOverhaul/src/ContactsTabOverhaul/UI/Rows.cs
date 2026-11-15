using System;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// Small UIX building blocks for our rows. Every row is a child of the Contacts list root (which has a VerticalLayout),
// so it is laid out like a contact row; inside, a HorizontalLayout lines up a wide main element and narrow buttons.
//
// Button presses use the C# `LocalPressed` event rather than the serialized `Pressed` delegate: Resonite can only save
// delegates that point at [SyncMethod]s on components, and these rows are temporary userspace UI that is never saved.
internal static class Rows
{
    public const float Height = 32f;

    // Starts a row (returned in `row`) and a builder nested inside its horizontal layout. The builder is throwaway:
    // a fresh one per row, so the dialog's own builders are never disturbed.
    public static UIBuilder Begin(Slot listRoot, string name, colorX background, out Slot row)
    {
        var ui = new UIBuilder(listRoot);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Style.MinHeight = Height;
        var panel = ui.Panel(background);
        panel.Slot.Name = name;
        row = panel.Slot;
        ui.Style.ForceExpandWidth = false;
        ui.HorizontalLayout(4f, 2f);
        return ui;
    }

    public static Button WideButton(UIBuilder ui, string label, colorX color, Action onPress)
    {
        Flexible(ui);
        ui.Style.ButtonColor = color;
        ui.Style.ButtonTextAlignment = Alignment.MiddleLeft;
        var button = ui.Button((LocaleString)label);
        button.Label.ParseRichText.Value = false;   // folder names are shown literally, never as rich text
        button.LocalPressed += (_, _) => Guard.Run("a folder button", onPress);
        return button;
    }

    public static Button SmallButton(UIBuilder ui, string label, float width, Action onPress)
    {
        Fixed(ui, width);
        ui.Style.ButtonColor = RadiantUI_Constants.BUTTON_COLOR;
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var button = ui.Button((LocaleString)label);
        button.LocalPressed += (_, _) => Guard.Run("a folder button", onPress);
        return button;
    }

    // A fixed-width button showing an icon. Returns the button and the icon image (to recolour it later).
    public static (Button Button, Image Icon) IconButton(UIBuilder ui, Uri icon, float width, Action onPress)
    {
        Fixed(ui, width);
        var button = ui.Button(icon, RadiantUI_Constants.BUTTON_COLOR, colorX.White);
        button.LocalPressed += (_, _) => Guard.Run("a toolbar button", onPress);
        return (button, button.Slot[0].GetComponent<Image>());
    }

    // A blank, flexible gap that pushes the following elements to the right (or fills the rest of the row).
    public static void Spacer(UIBuilder ui)
    {
        Flexible(ui);
        ui.Empty("Spacer");
    }

    // A colour swatch: a blank button in `color` that shares the row's width with its neighbours.
    public static Button Swatch(UIBuilder ui, colorX color, Action onPress)
    {
        Flexible(ui);
        ui.Style.MinWidth = 16f;
        ui.Style.ButtonTextAlignment = Alignment.MiddleCenter;
        var button = ui.Button((LocaleString)"");
        button.SetColors(color);
        button.LocalPressed += (_, _) => Guard.Run("a colour swatch", onPress);
        return button;
    }

    // A single-line text box. onDone runs when editing ends (Enter, or clicking away) with the new text.
    public static TextField NameField(UIBuilder ui, string text, Action<string> onDone)
    {
        Flexible(ui);
        var field = ui.TextField(text, parseRTF: false);
        var editor = field.Editor.Target;
        editor.LocalEditingFinished += e => Guard.Run("renaming a folder", () => onDone(e.TargetString ?? ""));
        return field;
    }

    public static Text Label(UIBuilder ui, string text)
    {
        Flexible(ui);
        var label = ui.Text((LocaleString)text, bestFit: true, Alignment.MiddleLeft);
        label.ParseRichText.Value = false;
        return label;
    }

    private static void Flexible(UIBuilder ui)
    {
        ui.Style.MinWidth = -1f;
        ui.Style.PreferredWidth = -1f;
        ui.Style.FlexibleWidth = 1f;
    }

    private static void Fixed(UIBuilder ui, float width)
    {
        ui.Style.MinWidth = width;
        ui.Style.PreferredWidth = width;
        ui.Style.FlexibleWidth = -1f;
    }
}
