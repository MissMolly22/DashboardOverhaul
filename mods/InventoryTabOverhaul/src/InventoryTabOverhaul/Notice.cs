using System.Collections.Generic;
using Elements.Core;
using FrooxEngine;

namespace InventoryTabOverhaul;

// Short messages about the Inventory ("Can't move that there: …", "Folder not found"), shown in the Inventory's own
// path bar for a few seconds, rather than as the game's notification that floats in front of you in the world.
internal static class Notice
{
    private const float Seconds = 6f;
    private const float LongSeconds = 10f;   // problems (red) stay a little longer

    public sealed record Message(string Text, colorX Color, double Until);

    private static readonly Dictionary<InventoryBrowser, Message> Current = new();

    public static Message? Of(InventoryBrowser browser) =>
        Current.TryGetValue(browser, out var message) && browser.Time.WorldTime < message.Until ? message : null;

    // Safe to call from a background task: the message is put up in the Inventory's own world.
    public static void Show(InventoryBrowser browser, string text, colorX color)
    {
        if (browser == null || browser.IsRemoved) return;
        browser.RunSynchronously(() => Guard.Run("showing a message", () =>
        {
            float seconds = color == colorX.Red ? LongSeconds : Seconds;
            var message = new Message(text, color, browser.Time.WorldTime + seconds);
            Current[browser] = message;
            BrowserPatches.RedrawPathBar(browser);
            browser.RunInSeconds(seconds + 0.1f, () => Guard.Run("clearing a message", () =>
            {
                if (Current.TryGetValue(browser, out var now) && now == message)
                {
                    Current.Remove(browser);
                    if (!browser.IsRemoved) BrowserPatches.RedrawPathBar(browser);
                }
            }));
        }));
    }

    public static void Clear(InventoryBrowser browser)
    {
        if (Current.Remove(browser)) BrowserPatches.RedrawPathBar(browser);
    }
}
