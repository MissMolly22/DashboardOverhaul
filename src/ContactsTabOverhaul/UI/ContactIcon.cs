using System;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using SkyFrost.Base;

namespace ContactsTabOverhaul;

// The contact-status icon that replaces the engine's Add / Accept request button: a person bust with a small badge.
//
//   white bust, +       not a contact          press: send a contact request
//   yellow bust, timer  you asked, no answer   press twice: cancel your request
//   purple bust, ?      they asked you         press: accept
//   green bust, check   contacts both ways     (no action; Remove is in the gear panel)
//
// The game's icon set has no plain person bust that can be recoloured, so the bust is built from two circle
// sprites: a head, and a circle cut in half by a Mask (a UIX Mask hides its children outside its own rectangle).
// The badges are the game's own icons.
internal static class ContactIcon
{
    private enum Relation { None, Pending, TheyRequested, Mutual }

    // How the contact list stores it: a request you sent is an Accepted contact they haven't accepted (IsAccepted is
    // their side); a request they sent you is Requested; anything else (a search result, ignored) isn't a contact.
    private static Relation Of(Contact contact) => contact.ContactStatus switch
    {
        ContactStatus.Accepted => contact.IsAccepted ? Relation.Mutual : Relation.Pending,
        ContactStatus.Requested => Relation.TheyRequested,
        _ => Relation.None,
    };

    public static Button Add(ContactsDialog dialog, UIBuilder ui, Contact contact)
    {
        var relation = Of(contact);
        var (color, badge) = relation switch
        {
            Relation.Pending => (RadiantUI_Constants.Hero.YELLOW, OfficialAssets.Common.Icons.Timer),
            Relation.TheyRequested => (RadiantUI_Constants.Hero.PURPLE, OfficialAssets.Common.Icons.Round_Questionmark),
            Relation.Mutual => (RadiantUI_Constants.Hero.GREEN, OfficialAssets.Common.Icons.Check),
            _ => (colorX.White, OfficialAssets.Common.Icons.Plus),
        };

        var button = ContactActions.SquareButton(ui);
        var icon = Box(button.Slot, "Contact Icon", float2.Zero, float2.One);
        icon.OffsetMin.Value = new float2(5f, 4f);
        icon.OffsetMax.Value = new float2(-5f, -4f);
        var circle = ui.CircleSprite;
        Shape(icon.Slot, "Head", new float2(0.18f, 0.50f), new float2(0.54f, 0.92f), circle, color);
        var shoulders = Shape(icon.Slot, "Shoulders", new float2(0.04f, 0.04f), new float2(0.68f, 0.46f), null, colorX.White);
        shoulders.Slot.AttachComponent<Mask>().ShowMaskGraphic.Value = false;
        Shape(shoulders.Slot, "Dome", new float2(0f, -1f), new float2(1f, 1f), circle, color);   // top half shows
        var badgeBack = Shape(icon.Slot, "Badge", new float2(0.54f, 0f), new float2(1f, 0.50f), circle, RadiantUI_Constants.BUTTON_COLOR);
        Shape(badgeBack.Slot, "Badge Icon", new float2(0.14f, 0.14f), new float2(0.86f, 0.86f), badgeBack.Slot.AttachSprite(badge), color);

        button.LocalPressed += (pressed, data) => Guard.Run("the contact icon", () => Press(dialog, contact, relation, pressed, data));
        return button;
    }

    private static void Press(ContactsDialog dialog, Contact contact, Relation relation, IButton button, ButtonEventData data)
    {
        switch (relation)
        {
            case Relation.None:
            case Relation.TheyRequested:
                dialog.OnAddContact(button, data);   // the engine's own Add / Accept request
                break;
            case Relation.Pending:
                // The engine's Remove asks for a second press with a label change, which an icon can't show; flash
                // the button red instead. Withdrawing a request is removing the not-yet-accepted contact.
                if (button.Confirm("", 2f, RadiantUI_Constants.Hero.RED)) dialog.Engine.Cloud.Contacts.RemoveContact(contact);
                break;
        }
    }

    private static RectTransform Box(Slot parent, string name, float2 min, float2 max)
    {
        var slot = parent.AddSlot(name);
        var rect = slot.AttachComponent<RectTransform>();
        rect.AnchorMin.Value = min;
        rect.AnchorMax.Value = max;
        return rect;
    }

    private static Image Shape(Slot parent, string name, float2 min, float2 max, IAssetProvider<Sprite>? sprite, colorX tint)
    {
        var image = Box(parent, name, min, max).Slot.AttachComponent<Image>();
        image.Sprite.Target = sprite!;   // null = a plain rectangle (used as the mask's shape)
        image.Tint.Value = tint;
        return image;
    }
}
