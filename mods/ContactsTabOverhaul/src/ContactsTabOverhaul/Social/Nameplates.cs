using System.Collections.Generic;
using ContactsTabOverhaul.Model;
using FrooxEngine;

namespace ContactsTabOverhaul;

// Per-person "hide custom nameplate": that person shows their regular nameplate to you; everyone else keeps theirs.
//
// How nameplates work: every user has two, the custom one inside their avatar and the regular one your own game
// creates (UserRoot builds a local "Local Name Badge" slot with the default name tag, badges and live indicator). Each has an AvatarNameplateVisibilityDriver, and its ShouldBeVisible decides which shows,
// mainly from the global "Show custom nameplates" setting. ShouldBeVisibleWithDefaultStyle below is that same decision with the
// setting treated as off for the chosen people; everyone else goes through the engine's own code.
internal static class Nameplates
{
    // Prefix on AvatarNameplateVisibilityDriver.ShouldBeVisible. Returns true when it decided (result set).
    public static bool TryDecide(AvatarNameplateVisibilityDriver driver, out bool visible)
    {
        visible = false;
        string? owner = driver.Engine.Cloud.CurrentUserID;
        string? userId = driver.Slot.ActiveUser?.UserID;
        if (owner == null || userId == null || !FolderBook.For(owner).UsesDefaultNameplate(userId)) return false;
        visible = ShouldBeVisibleWithDefaultStyle(driver);
        return true;
    }

    // The same for the "live" (streaming) indicator, which makes its own custom-or-regular choice
    // (AvatarLiveIndicator.ShouldBeVisible): only the regular one shows for chosen people.
    public static bool TryDecideLive(FrooxEngine.CommonAvatar.AvatarLiveIndicator indicator, out bool visible)
    {
        visible = false;
        string? owner = indicator.Engine.Cloud.CurrentUserID;
        string? userId = indicator.Slot.ActiveUser?.UserID;
        if (owner == null || userId == null || !FolderBook.For(owner).UsesDefaultNameplate(userId)) return false;
        var slot = indicator.Slot;
        visible = slot.IsLocalElement &&
                  !(slot.ActiveUserRoot != null && !slot.ActiveUser!.HasProxyAvatar && slot.ActiveUser.IsRenderingLocallyBlocked);
        return true;
    }

    // The engine's ShouldBeVisible (AvatarNameplateVisibilityDriver) with "use custom nameplates" off.
    private static bool ShouldBeVisibleWithDefaultStyle(AvatarNameplateVisibilityDriver driver)
    {
        if (driver._hideLocally) return false;
        var visibility = driver._settings?.NameplateVisibility.Value ?? NameplateVisibility.All;
        if (visibility == NameplateVisibility.None) return false;
        var slot = driver.Slot;
        if (!slot.IsLocalElement) return false;   // the custom nameplate (part of their avatar)
        if (slot.ActiveUserRoot != null)
        {
            var user = slot.ActiveUser;
            if (!user.HasProxyAvatar && user.IsRenderingLocallyBlocked) return false;
            if (visibility == NameplateVisibility.NonContacts && !driver.AlwaysShowToContacts.Value &&
                (driver.IsUnderLocalUser || driver.Cloud.Contacts.IsContact(user.UserID)))
                return false;
        }
        return true;
    }

    // After the setting changes: re-evaluate that person's nameplates in every world they're in.
    public static void Refresh(Engine engine, string userId)
    {
        var worlds = new List<World>();
        engine.WorldManager.GetWorlds(worlds);
        foreach (var world in worlds)
        {
            world.RunSynchronously(() => Guard.RunSocial("updating nameplates", () =>
            {
                // includeLocal: the regular name tag, badges and live indicator live in the user's "Local Name Badge",
                // a local slot that component searches skip by default.
                foreach (var user in world.AllUsers)
                    if (user.UserID == userId && user.Root?.Slot is { } root)
                        foreach (var driver in root.GetComponentsInChildren<AvatarNameplateVisibilityDriver>(includeLocal: true))
                            driver.UpdateVisibility();
            }));
        }
    }
}
