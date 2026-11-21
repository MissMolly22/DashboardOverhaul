using FrooxEngine;
using HarmonyLib;
using SkyFrost.Base;

namespace ContactsTabOverhaul.Patches;

// The Harmony hooks into ContactsDialog and ContactItem. Each one is a thin wrapper: the real work lives in
// ListLayout, ContactLoader and FolderMenu, and every call goes through Guard so an exception switches the mod off
// instead of breaking the screen. Prefixes that skip the original only do so after their own work succeeded.
internal static class DialogPatches
{
    public static void Apply(Harmony harmony)
    {
        // Patched by name, one at a time, so a missing method fails here (and ContactsTabOverhaul.OnEngineInit unpatches
        // everything) rather than leaving half the hooks in place.
        Patch(harmony, typeof(ContactsDialog), "OnAttach", prefix: nameof(BeforeAttach), postfix: nameof(AfterAttach));
        Patch(harmony, typeof(ContactsDialog), "OnCommonUpdate", prefix: nameof(BeforeCommonUpdate));
        Patch(harmony, typeof(ContactsDialog), "UpdateContactItem", prefix: nameof(BeforeUpdateContactItem));
        Patch(harmony, typeof(ContactsDialog), "OpenContactPage", prefix: nameof(BeforeOpenContactPage));
        Patch(harmony, typeof(ContactsDialog), "SearchTextChanged", prefix: nameof(BeforeSearchTextChanged));
        Patch(harmony, typeof(ContactsDialog), "UpdateSelectedContactUI", postfix: nameof(AfterUpdateSelectedContactUI));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ContactItem), "Update", [typeof(Contact), typeof(ContactData)]),
            prefix: new HarmonyMethod(typeof(DialogPatches), nameof(BeforeItemUpdate)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ContactItem), "UpdateUnreadCount", [typeof(int)]),
            prefix: new HarmonyMethod(typeof(DialogPatches), nameof(BeforeUpdateUnreadCount)));
        Patch(harmony, typeof(SessionItem), "OnSelected", postfix: nameof(AfterSessionSelected));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(SessionItem), "Update", [typeof(SessionInfo), typeof(bool)]),
            postfix: new HarmonyMethod(typeof(DialogPatches), nameof(AfterSessionUpdate)));
        // Per-person view settings (gear panel): personal space and custom nameplates.
        harmony.Patch(AccessTools.DeclaredMethod(typeof(FrooxEngine.User), "UpdateBlocking", [typeof(bool)]),
            postfix: new HarmonyMethod(typeof(DialogPatches), nameof(AfterUpdateBlocking)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(AvatarNameplateVisibilityDriver), "ShouldBeVisible"),
            prefix: new HarmonyMethod(typeof(DialogPatches), nameof(BeforeShouldBeVisible)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(FrooxEngine.CommonAvatar.AvatarLiveIndicator), "ShouldBeVisible"),
            prefix: new HarmonyMethod(typeof(DialogPatches), nameof(BeforeLiveShouldBeVisible)));
    }

    // The same choice for the live (streaming) indicator.
    private static bool BeforeLiveShouldBeVisible(FrooxEngine.CommonAvatar.AvatarLiveIndicator __instance, ref bool __result)
    {
        if (Guard.SocialDisabled) return true;
        bool decided = false, visible = false;
        Guard.RunSocial("choosing a live indicator", () => decided = Nameplates.TryDecideLive(__instance, out visible));
        if (decided) __result = visible;
        return !decided;
    }

    // After the engine works out someone's blocking: add personal space hiding if they're in your space.
    private static void AfterUpdateBlocking(FrooxEngine.User __instance)
    {
        if (!Guard.SocialDisabled) Guard.RunSocial("applying personal space", () => PersonalSpace.AfterUpdateBlocking(__instance));
    }

    // Decides nameplate visibility for people whose custom nameplate you've hidden; everyone else runs the original.
    private static bool BeforeShouldBeVisible(AvatarNameplateVisibilityDriver __instance, ref bool __result)
    {
        if (Guard.SocialDisabled) return true;
        bool decided = false, visible = false;
        Guard.RunSocial("choosing a nameplate", () => decided = Nameplates.TryDecide(__instance, out visible));
        if (decided) __result = visible;
        return !decided;
    }

    private static void Patch(Harmony harmony, System.Type type, string method, string? prefix = null, string? postfix = null) =>
        harmony.Patch(AccessTools.DeclaredMethod(type, method),
            prefix: prefix == null ? null : new HarmonyMethod(typeof(DialogPatches), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(DialogPatches), postfix));

    // OnAttach builds the whole screen once, the first time the Contacts tab is shown; the dialog then lives until the
    // dash is rebuilt. Before it runs we start queueing contact rows (ContactLoader); after it, our rows are set up.
    private static void BeforeAttach(ContactsDialog __instance) =>
        Guard.Run("starting the Contacts list", () => ContactLoader.BeginAttach(__instance));

    private static void AfterAttach(ContactsDialog __instance) =>
        Guard.Run("building the Contacts header", () =>
        {
            ContactLoader.EndAttach(__instance);
            ListLayout.Attach(__instance);
        });

    // OnCommonUpdate runs every frame. First we build a few more queued rows, then, when something has set `sortList`
    // (a contact changed, unread counts changed, or the tab was re-opened), we sort in our own order and clear the
    // flag so the original skips its sort. If anything fails the flag stays set and the original sorts as usual.
    private static void BeforeCommonUpdate(ContactsDialog __instance)
    {
        if (Guard.Disabled)
        {
            ListLayout.Teardown(__instance);
            NotesPanel.Teardown(__instance);
            GearPanel.Teardown(__instance);
            SessionPanel.Close(__instance);
            ContactLoader.Flush(__instance);
            return;
        }
        Guard.Run("building contact rows", () => ContactLoader.Drain(__instance));
        if (!__instance.sortList) return;
        if (Guard.Run("sorting the Contacts list", () => ListLayout.Sort(__instance))) __instance.sortList = false;
        else ListLayout.Teardown(__instance);
    }

    // During the first build, queue the contact instead of building its row now (see ContactLoader).
    private static bool BeforeUpdateContactItem(ContactsDialog __instance, ContactData data)
    {
        if (Guard.Disabled) return true;
        bool deferred = false;
        Guard.Run("queueing a contact row", () => deferred = ContactLoader.TryDefer(__instance, data));
        return !deferred;
    }

    // Opening a contact's page (from a notification, say) while rows are still being built: build that row first,
    // so the engine finds it instead of fetching the user from the cloud as a stranger.
    private static void BeforeOpenContactPage(ContactsDialog __instance, string userId) =>
        Guard.Run("opening a contact", () => ContactLoader.CreateNow(__instance, userId));

    // Replaces the engine's search filter. The engine's version sets every row's visibility on each keystroke (each
    // write re-activates the whole row, even if nothing changed), then our collapse rules had to be re-applied on
    // top. Ours does both in one pass and only touches rows that change. The rest is the engine's own behaviour:
    // clear the previous cloud search results and restart the 0.5 s timer for the cloud user search.
    private static bool BeforeSearchTextChanged(ContactsDialog __instance)
    {
        if (Guard.Disabled) return true;
        bool handled = false;
        Guard.Run("filtering the Contacts list", () =>
        {
            foreach (var result in __instance._searchResultItems) result.Slot.Destroy();
            __instance._searchResultItems.Clear();
            handled = ListLayout.Filter(__instance);
            if (handled) __instance.globalSearchTimer = 0.5;
        });
        return !handled;
    }

    // Clicking a session tile in the middle column. The engine does nothing here; we open the people panel.
    private static void AfterSessionSelected(SessionItem __instance) =>
        Guard.Run("opening the people panel", () => SessionPanel.Toggle(__instance));

    // A session tile got fresh details from the cloud; refresh the people panel if it's showing that session.
    private static void AfterSessionUpdate(SessionItem __instance) =>
        Guard.Run("refreshing the people panel", () => SessionPanel.SessionUpdated(__instance));

    // The engine rebuilds the selected contact's action buttons whenever the selection or that contact changes.
    private static void AfterUpdateSelectedContactUI(ContactsDialog __instance) =>
        Guard.Run("adding the contact buttons", () => ContactActions.Add(__instance));

    // A contact request someone sent you counts as one unread message on their row. The row's unread number is all
    // HasMessages looks at, so the request sorts to the top, shows in the unread view and is never hidden by a
    // collapsed folder. The engine resets the number after every status change (UpdateContactItem), so it goes away
    // by itself once the request is accepted or ignored.
    private static void BeforeUpdateUnreadCount(ContactItem __instance, ref int count)
    {
        if (Guard.Disabled) return;
        int extra = 0;
        Guard.Run("counting a contact request", () => extra = ListLayout.IsIncomingRequest(__instance.Contact) ? 1 : 0);
        count += extra;
    }

    // Engine bug fix: ContactItem.Update appends the contact's alternate names to the row's list on every update
    // (every status change), so the list keeps growing for as long as the game runs, and every search scans all the
    // copies. Clearing it first keeps exactly one copy. Only when new names are supplied, as the engine only adds then.
    private static void BeforeItemUpdate(ContactItem __instance, Contact contact)
    {
        if (Guard.Disabled || contact?.AlternateUsernames == null) return;
        Guard.Run("updating a contact row", () =>
        {
            __instance._alternateNames.Clear();
            ListLayout.ForgetSearchNames(__instance);
        });
    }
}
