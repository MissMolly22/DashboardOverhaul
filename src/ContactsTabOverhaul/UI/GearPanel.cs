using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;

namespace ContactsTabOverhaul;

// The gear panel: the contact's Remove / Ignore request / Ban / Block buttons, moved out of the action row into a
// panel over the top of the messages column. The gear icon (ContactActions) opens and closes it.
//
// These are the engine's own buttons, moved rather than copied: the engine keeps references to them
// (_banAllButton, _unblockedButton, …) and recolours them every frame in UpdateBanButtons to show the current ban
// and block state, and Remove asks for a second press to confirm. Moving keeps all of that working unchanged.
// Each time the engine rebuilds the row it makes new buttons, so the previous ones in the panel are destroyed first.
internal static class GearPanel
{
    // The engine's handlers for the buttons that belong in this panel. Buttons are recognised by what they do
    // (their Pressed delegate) rather than by their label, which is translated.
    private static readonly HashSet<string> Handlers =
        ["OnRemoveContact", "OnIgnoreRequest", "OnBanFromAll", "OnBanFromCurrent", "OnUnblock", "OnAvatarBlock", "OnMutualBlock"];

    private const float RowHeight = 36f;

    private sealed class State
    {
        public Slot? Panel;
        public Slot? Content;
        public bool Open;
        public bool HasButtons;
        public bool TornDown;
        public Image? Icon;
    }

    private static readonly ConditionalWeakTable<ContactsDialog, State> States = new();

    public static string? HandlerOf(Button button) => button.Pressed.Target?.Method.Name;

    // Moves this contact's management buttons from the action row into the panel. Returns whether there were any.
    public static bool TakeButtons(ContactsDialog dialog, Slot row)
    {
        var state = States.GetValue(dialog, _ => new State());
        state.Panel ??= Build(dialog, state);
        state.Content!.DestroyChildren();   // the previous contact's buttons

        var slots = new List<Slot>();
        foreach (var button in row.GetComponentsInChildren<Button>())
        {
            if (HandlerOf(button) is not { } handler || !Handlers.Contains(handler)) continue;
            // The three block buttons share a small vertical stack; that stack moves as one.
            var slot = button.Slot.Parent == row ? button.Slot : button.Slot.Parent;
            if (!slots.Contains(slot)) slots.Add(slot);
        }
        foreach (var slot in slots)
        {
            int buttons = slot.GetComponentsInChildren<Button>().Count;
            slot.SetParent(state.Content, keepGlobalTransform: false);
            var layout = slot.GetComponentOrAttach<LayoutElement>();
            layout.MinHeight.Value = buttons * RowHeight + (buttons - 1) * 2f;
            layout.PreferredWidth.Value = -1f;
            layout.MinWidth.Value = -1f;
        }
        state.HasButtons = slots.Count > 0;
        UpdateVisible(state);
        return state.HasButtons;
    }

    // Our own per-person switches, above the engine's buttons: personal space, and their custom nameplate. Each is
    // highlighted like the engine's block buttons while it's on.
    public static void AddViewToggles(ContactsDialog dialog, Model.FolderBook book, string userId)
    {
        if (!States.TryGetValue(dialog, out var state) || state.Content == null) return;
        var ui = new UIBuilder(state.Content);
        RadiantUI_Constants.SetupDefaultStyle(ui);
        ui.Style.MinHeight = RowHeight;
        ui.Style.TextColor = RadiantUI_Constants.TEXT_COLOR;

        ViewToggle(ui, -200, () => book.HasPersonalSpace(userId),
            on => on ? "Personal space: on" : "Personal space: off",
            on =>
            {
                book.SetPersonalSpace(userId, on);
                PersonalSpace.CheckNow(dialog.Engine);
            });
        ViewToggle(ui, -100, () => !book.UsesDefaultNameplate(userId),
            on => on ? "Custom nameplate: shown" : "Custom nameplate: hidden",
            shown =>
            {
                book.SetDefaultNameplate(userId, !shown);
                Nameplates.Refresh(dialog.Engine, userId);
            }, highlightWhenOff: true);
        state.HasButtons = true;
        UpdateVisible(state);
    }

    // A two-state button. `order` puts it before the engine's buttons, which keep their own (positive) order.
    private static void ViewToggle(UIBuilder ui, long order, Func<bool> isOn, Func<bool, string> label, Action<bool> set,
        bool highlightWhenOff = false)
    {
        var button = ui.Button((LocaleString)label(isOn()));
        button.Slot.OrderOffset = order;
        void Paint(bool on) => button.SetColors(on != highlightWhenOff ? ContactsDialog.BLOCK_ON_COLOR : RadiantUI_Constants.BUTTON_COLOR);
        Paint(isOn());
        button.LocalPressed += (_, _) => Guard.Run("a contact view setting", () =>
        {
            bool on = !isOn();
            set(on);
            button.Label.Content.Value = label(on);
            Paint(on);
        });
    }

    // Nothing to manage (no contact selected, or yourself).
    public static void Clear(ContactsDialog dialog)
    {
        if (!States.TryGetValue(dialog, out var state)) return;
        state.Content?.DestroyChildren();
        state.HasButtons = false;
        UpdateVisible(state);
    }

    public static void Toggle(ContactsDialog dialog)
    {
        var state = States.GetValue(dialog, _ => new State());
        state.Open = !state.Open;
        UpdateVisible(state);
    }

    public static void SetIcon(ContactsDialog dialog, Image icon)
    {
        var state = States.GetValue(dialog, _ => new State());
        state.Icon = icon;
        UpdateVisible(state);
    }

    // When the mod switches itself off: drop the panel and have the engine rebuild its own button row.
    public static void Teardown(ContactsDialog dialog)
    {
        if (!States.TryGetValue(dialog, out var state) || state.TornDown) return;
        state.TornDown = true;
        if (state.Panel is { IsRemoved: false }) state.Panel.Destroy();
        state.Panel = state.Content = null;
        dialog.UpdateSelectedContactUI();
    }

    private static void UpdateVisible(State state)
    {
        bool show = state.Open && state.HasButtons;
        if (state.Panel is { IsRemoved: false } && state.Panel.ActiveSelf != show) state.Panel.ActiveSelf = show;
        if (state.Icon is { IsRemoved: false }) state.Icon.Tint.Value = state.Open ? RadiantUI_Constants.Hero.CYAN : colorX.White;
    }

    // Over the top of the messages column, above the notes panel.
    private static Slot Build(ContactsDialog dialog, State state)
    {
        var ui = Overlay.Create(Overlay.MessagesColumn(dialog), "ContactsTabOverhaul Manage", new float2(0f, 0.3f), float2.One,
            long.MaxValue / 2, out var root);
        ui.Style.MinHeight = 32f;
        ui.Style.FlexibleHeight = -1f;
        var title = ui.Text((LocaleString)"Manage contact", bestFit: true, Alignment.MiddleLeft);
        title.Color.Value = RadiantUI_Constants.TEXT_COLOR;
        ui.Style.MinHeight = -1f;
        ui.Style.FlexibleHeight = 1f;
        ui.Style.ForceExpandHeight = false;
        ui.VerticalLayout(4f);
        state.Content = ui.Root;
        root.ActiveSelf = false;
        return root;
    }
}
