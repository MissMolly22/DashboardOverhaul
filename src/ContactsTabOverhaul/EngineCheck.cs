using System;
using System.Collections.Generic;
using FrooxEngine;
using FrooxEngine.UIX;
using HarmonyLib;

namespace ContactsTabOverhaul;

// Checks, before anything is patched, that every engine member the mod touches still exists with the type we expect.
// We compile against publicized assemblies, so code like `dialog._listRoot` reads a private field directly. If a
// Resonite update renames that field, nothing fails at build time: the method using it throws MissingFieldException
// the first time it runs. Checking up front by name turns that into one clear log line and a clean "stay off".
internal static class EngineCheck
{
    private static readonly (string Name, Type Type)[] DialogFields =
    [
        ("_listRoot", typeof(SyncRef<Slot>)),
        ("_contactItems", typeof(Dictionary<string, ContactItem>)),
        ("sortList", typeof(bool)),
        ("_searchBar", typeof(SyncRef<TextField>)),
        ("actionsUi", typeof(UIBuilder)),
        ("_searchResultItems", typeof(List<ContactItem>)),
        ("globalSearchTimer", typeof(double)),
        ("_messagesScrollRect", typeof(SyncRef<ScrollRect>)),
        ("_sendMessageButton", typeof(SyncRef<Button>)),
        ("_userActionsRoot", typeof(SyncRef<Slot>)),
    ];

    private static readonly (string Name, Type[] Parameters)[] DialogMethods =
    [
        ("OnAttach", []),
        ("OnCommonUpdate", []),
        ("GetOrderNumber", [typeof(ContactItem)]),
        ("SearchTextChanged", [typeof(TextEditor)]),
        ("UpdateSelectedContactUI", []),
        ("UpdateContactItem", [typeof(SkyFrost.Base.ContactData)]),
        ("OpenContactPage", [typeof(string)]),
        // The buttons the action row is reworked around, recognised by these handlers (see GearPanel).
        ("OnAddContact", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnRemoveContact", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnIgnoreRequest", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnBanFromAll", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnBanFromCurrent", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnUnblock", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnAvatarBlock", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnMutualBlock", [typeof(IButton), typeof(ButtonEventData)]),
        ("OnRequestInvite", [typeof(IButton), typeof(ButtonEventData)]),
    ];

    public static List<string> FindMissingMembers()
    {
        var missing = new List<string>();
        foreach (var (name, type) in DialogFields)
        {
            var field = AccessTools.DeclaredField(typeof(ContactsDialog), name);
            if (field == null || field.FieldType != type) missing.Add($"ContactsDialog.{name} ({type.Name})");
        }
        foreach (var (name, parameters) in DialogMethods)
            if (AccessTools.DeclaredMethod(typeof(ContactsDialog), name, parameters) == null) missing.Add($"ContactsDialog.{name}()");

        foreach (var name in new[] { "HasMessages", "Contact", "Data", "Username", "AlternateNames" })
            if (AccessTools.DeclaredProperty(typeof(ContactItem), name) == null) missing.Add("ContactItem." + name);
        if (AccessTools.DeclaredProperty(typeof(ContactsDialog), "SelectedContact") == null) missing.Add("ContactsDialog.SelectedContact");
        if (AccessTools.DeclaredField(typeof(ContactItem), "_alternateNames")?.FieldType != typeof(SyncFieldList<string>))
            missing.Add("ContactItem._alternateNames");
        if (AccessTools.DeclaredField(typeof(ContactItem), "_dialog")?.FieldType != typeof(ContactsDialog))
            missing.Add("ContactItem._dialog");
        if (AccessTools.DeclaredMethod(typeof(ContactItem), "Update", [typeof(SkyFrost.Base.Contact), typeof(SkyFrost.Base.ContactData)]) == null)
            missing.Add("ContactItem.Update(Contact, ContactData)");
        if (AccessTools.DeclaredMethod(typeof(ContactItem), "UpdateUnreadCount", [typeof(int)]) == null)
            missing.Add("ContactItem.UpdateUnreadCount(int)");
        // Status data the Inactive folder relies on (SkyFrost.Base, the cloud client library).
        if (AccessTools.Property(typeof(SkyFrost.Base.ContactData), "CurrentStatus") == null) missing.Add("ContactData.CurrentStatus");
        if (AccessTools.Property(typeof(SkyFrost.Base.UserStatus), "OnlineStatus") == null) missing.Add("UserStatus.OnlineStatus");
        // The people panel: session tiles, and the people each session reports.
        if (AccessTools.DeclaredMethod(typeof(SessionItem), "OnSelected") == null) missing.Add("SessionItem.OnSelected");
        if (AccessTools.DeclaredMethod(typeof(SessionItem), "Update", [typeof(SkyFrost.Base.SessionInfo), typeof(bool)]) == null)
            missing.Add("SessionItem.Update(SessionInfo, bool)");
        if (AccessTools.DeclaredProperty(typeof(SessionItem), "SessionInfo") == null) missing.Add("SessionItem.SessionInfo");
        if (AccessTools.Property(typeof(SkyFrost.Base.SessionInfo), "SessionUsers") == null) missing.Add("SessionInfo.SessionUsers");
        if (AccessTools.DeclaredField(typeof(ContactsDialog), "_sessionsRoot")?.FieldType != typeof(SyncRef<Slot>))
            missing.Add("ContactsDialog._sessionsRoot");
        // Personal space and per-person nameplates.
        if (AccessTools.DeclaredMethod(typeof(User), "UpdateBlocking", [typeof(bool)]) == null) missing.Add("User.UpdateBlocking");
        foreach (var flag in new[] { "IsRenderingLocallyBlocked", "IsCollisionLocallyBlocked" })
            if (AccessTools.DeclaredProperty(typeof(User), flag)?.SetMethod == null) missing.Add("User." + flag);
        if (AccessTools.DeclaredProperty(typeof(UserRoot), "HeadPosition") == null) missing.Add("UserRoot.HeadPosition");
        if (AccessTools.PropertyGetter(typeof(AvatarNameplateVisibilityDriver), "ShouldBeVisible") == null)
            missing.Add("AvatarNameplateVisibilityDriver.ShouldBeVisible");
        foreach (var field in new[] { "_hideLocally", "_settings" })
            if (AccessTools.DeclaredField(typeof(AvatarNameplateVisibilityDriver), field) == null)
                missing.Add("AvatarNameplateVisibilityDriver." + field);
        if (AccessTools.DeclaredMethod(typeof(AvatarNameplateVisibilityDriver), "UpdateVisibility") == null)
            missing.Add("AvatarNameplateVisibilityDriver.UpdateVisibility");
        if (AccessTools.PropertyGetter(typeof(FrooxEngine.CommonAvatar.AvatarLiveIndicator), "ShouldBeVisible") == null)
            missing.Add("AvatarLiveIndicator.ShouldBeVisible");
        // The toolbar's unread count.
        if (AccessTools.Property(typeof(SkyFrost.Base.MessageManager), "TotalUnreadCount") == null) missing.Add("MessageManager.TotalUnreadCount");
        if (AccessTools.DeclaredMethod(typeof(Userspace), "OpenContextMenu", [typeof(Slot), typeof(ContextMenuOptions), typeof(Func<ContextMenu, System.Threading.Tasks.Task>)]) == null)
            missing.Add("Userspace.OpenContextMenu");
        if (AccessTools.TypeByName("FrooxEngine.UIX.UIBuilder") != typeof(UIBuilder)) missing.Add("UIBuilder");
        return missing;
    }
}
