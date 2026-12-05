using System;
using System.Collections.Generic;
using System.Linq;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using HarmonyLib;
using ResoniteModLoader;

namespace HomeTabOverhaul;

// The dash's sync status facet ("All Synced", "Syncing 3 Items"). Once any upload has failed, the game turns it into a
// red "Sync Error" box for the rest of the session: the game never clears the error, and the facet shows the error in
// place of everything else, so uploads after it can't be seen.
//
// The game keeps that error in RecordManager.LastFailReason, which the facet reads. With the mod on, the mod takes the
// error out of there each frame (after the game's own update) and keeps it itself, so the facet carries on showing
// what's syncing or All Synced. The error is shown as a small red line along the bottom of the facet instead. That line
// isn't saved (it's made again each session). With the mod switched off the error is handed back to the game, so the
// facet shows it the game's way again.
internal static class SyncBar
{
    private const long OutOfSpaceBytes = 10485760;   // the game's own threshold for "out of space"
    private const string LineName = "HomeTabOverhaul Sync Error";
    private const double CheckEvery = 2.0;           // seconds between checks that every sync facet has its line

    private static string? _error;                   // the error taken from the game, while the mod is on
    private static DateTime _checkedAt;
    private static bool _described;
    private static bool _counted;

    private static string Path(Slot slot)
    {
        var names = new List<string>();
        for (var s = slot; s != null && names.Count < 8; s = s.Parent) names.Add(s.Name);
        names.Reverse();
        return string.Join("/", names);
    }

    public static void Apply(Harmony harmony)
    {
        var update = AccessTools.DeclaredMethod(typeof(RecordManager), nameof(RecordManager.Update))
                     ?? throw new MissingMethodException(nameof(RecordManager), nameof(RecordManager.Update));
        harmony.Patch(update, postfix: new HarmonyMethod(typeof(SyncBar), nameof(AfterUpdate)));
    }

    private static bool On => !Guard.SyncBar.Disabled && HomeTabOverhaul.Active;

    // Runs on the engine's update, every frame.
    private static void AfterUpdate(RecordManager __instance)
    {
        if (Guard.SyncBar.Disabled)
        {
            HandBack(__instance);
            return;
        }
        Guard.SyncBar.Run("watching for sync errors", () =>
        {
            if (!On)
            {
                if (_error != null)
                {
                    HandBack(__instance);
                    Lines(null);
                }
                return;
            }
            bool changed = false;
            if (__instance.LastFailReason is { } reason)
            {
                ResoniteMod.Msg("Sync status: an upload failed (" + reason + "); showing it under the sync status.");
                _error = reason;
                __instance.LastFailReason = null;
                changed = true;
            }
            if (_error != null && (changed || (DateTime.UtcNow - _checkedAt).TotalSeconds >= CheckEvery))
            {
                _checkedAt = DateTime.UtcNow;
                Lines(_error);
            }
        });
    }

    // With the mod off (or broken), the game gets its error back and shows it its own way.
    private static void HandBack(RecordManager records)
    {
        if (_error == null) return;
        records.LastFailReason ??= _error;
        _error = null;
    }

    // Puts the error line on every sync status in the dash (null: takes them away). Done in the dash's own world.
    private static void Lines(string? error)
    {
        var userspace = Userspace.UserspaceWorld;
        if (userspace == null || userspace.IsDestroyed) return;
        userspace.RunSynchronously(() => Guard.SyncBar.Run("showing the sync error", () =>
        {
            var statuses = userspace.RootSlot.GetComponentsInChildren<RecordSyncStatus>(includeLocal: true);
            if (!_counted)
            {
                _counted = true;
                ResoniteMod.Msg($"Sync status: found {statuses.Count} sync status(es) in the dash: " +
                                string.Join("; ", statuses.Select(s => $"{Path(s.Slot)} (enabled {s.Enabled}, host {Host(s)?.Name ?? "none"})")) +
                                ". Texts showing it: " + string.Join("; ", userspace.RootSlot.GetComponentsInChildren<Text>(t =>
                                    t.Content.Value?.Contains("Sync", StringComparison.OrdinalIgnoreCase) == true, includeLocal: true)
                                    .Take(8).Select(t => $"{Path(t.Slot)} \"{t.Content.Value}\" (driven {t.Content.IsDriven})")));
            }
            foreach (var status in statuses)
            {
                var host = Host(status);
                if (host == null) continue;
                var existing = host.FindChild(LineName);
                if (error == null || !On) existing?.Destroy();
                else ErrorLine(status, host, existing);
            }
        }));
    }

    // Where the line goes. In the game's sync facet the status sits on the facet's root ("SyncStatus"), which isn't a UI
    // element itself; the box you see is its child "Canvas", and the bar is drawn in "Canvas/Background". So the line goes
    // in Background (or the Canvas). For anything else: the facet, or the nearest UI element around the status.
    private static Slot? Host(RecordSyncStatus status)
    {
        if (status.Slot.FindChild("Canvas") is { } canvas && canvas.GetComponent<RectTransform>() != null)
            return canvas.FindChild("Background") is { } background && background.GetComponent<RectTransform>() != null ? background : canvas;
        var facet = status.Slot.GetComponentInParents<Facet>()?.Slot;
        if (facet?.GetComponent<RectTransform>() != null) return facet;
        return status.Slot.GetComponentInParents<RectTransform>()?.Slot;
    }

    // The error, in red, along the bottom of the facet, drawn over its content.
    private static void ErrorLine(RecordSyncStatus status, Slot host, Slot? existing)
    {
        var text = existing?.GetComponent<Text>();
        if (text == null)
        {
            existing?.Destroy();
            if (!_described)
            {
                _described = true;
                ResoniteMod.Msg($"Sync status: showing its error on \"{host.Name}\" (status on \"{status.Slot.Name}\"): " + Describe(host, 0));
            }
            var slot = host.AddSlot(LineName);
            slot.PersistentSelf = false;
            slot.AttachComponent<IgnoreLayout>();   // in case its new parent lays out its children
            var rect = slot.AttachComponent<RectTransform>();
            rect.AnchorMin.Value = new float2(0.04f, 0.03f);
            rect.AnchorMax.Value = new float2(0.96f, 0.32f);
            text = slot.AttachComponent<Text>();
            text.Align = Alignment.BottomCenter;
            text.AutoSize = true;
            text.AutoSizeMin.Value = 6f;
            text.AutoSizeMax.Value = 22f;
            text.Color.Value = colorX.FromHexCode("#ff8080");
        }
        var content = status.Cloud.Storage.CurrentStorageFree < OutOfSpaceBytes ? "⚠ Storage full: can't sync" : "⚠ Sync error: check the log";
        if (text.Content.Value != content) text.Content.Value = content;
    }

    // The facet's parts, once in the log, so the line's place can be checked: "Name[Component,…]{children}".
    private static string Describe(Slot slot, int depth)
    {
        var parts = string.Join(",", slot.Components.Select(c => c.GetType().Name));
        var children = depth >= 5 ? "" : string.Join(" ", slot.Children.Take(12).Select(c => Describe(c, depth + 1)));
        return $"{slot.Name}[{parts}]" + (children.Length > 0 ? "{" + children + "}" : "");
    }
}
