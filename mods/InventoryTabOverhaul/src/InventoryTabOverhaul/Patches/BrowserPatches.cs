using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.UIX;
using HarmonyLib;
using InventoryTabOverhaul.Storage;
using InventoryTabOverhaul.UI;

namespace InventoryTabOverhaul;

// The Harmony patches, and the per-browser state they share. Only inventory browsers in userspace are touched (the
// dash's Inventory screen, and any other private inventory panel you open); inventory browsers inside worlds are left
// alone. Every patch body runs through Guard.Run: once anything throws, the patches let the game's code run normally.
internal static class BrowserPatches
{
    private sealed class State
    {
        public Toolbar? Toolbar;
        public Sidebar? Sidebar;
        public DetailsPanel? Details;
        public Search? Search;
        public bool Editing;
        public bool WasMoving;
        public BrowserItem? LastSelected;
        public List<string>? PathChain;
        public bool PlacesDirty;
        public int Tick;
        public int ColorsVersion;
    }

    private static readonly Dictionary<InventoryBrowser, State> States = new();
    private static readonly Dictionary<string, RecordDirectory> GroupRoots = new();

    public static void Apply(Harmony harmony)
    {
        var self = typeof(BrowserPatches);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.OnItemSelected)),
            prefix: new HarmonyMethod(self, nameof(OnItemSelectedPrefix)) { priority = HarmonyLib.Priority.First },
            postfix: new HarmonyMethod(self, nameof(OnItemSelectedPostfix)) { priority = HarmonyLib.Priority.Last });
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.OnChanges)),
            postfix: new HarmonyMethod(self, nameof(OnChangesPostfix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.OnCommonUpdate)),
            postfix: new HarmonyMethod(self, nameof(OnCommonUpdatePostfix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BrowserDialog), nameof(BrowserDialog.SetPath)),
            postfix: new HarmonyMethod(self, nameof(SetPathPostfix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.Open)),
            prefix: new HarmonyMethod(self, nameof(OpenPrefix)),
            postfix: new HarmonyMethod(self, nameof(OpenPostfix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.OnDispose)),
            prefix: new HarmonyMethod(self, nameof(OnDisposePrefix)));

        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.UpdateDirectoryItems)),
            postfix: new HarmonyMethod(self, nameof(UpdateDirectoryItemsPostfix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryBrowser), nameof(InventoryBrowser.ProcessItem)),
            postfix: new HarmonyMethod(self, nameof(ProcessItemPostfix)));

        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryItemUI), nameof(InventoryItemUI.Open)),
            prefix: new HarmonyMethod(self, nameof(ItemOpenPrefix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(RecordDirectory), nameof(RecordDirectory.DeleteSubdirectory)),
            prefix: new HarmonyMethod(self, nameof(DeleteSubdirectoryPrefix)));

        Places.Changed += () => { foreach (var state in States.Values) state.PlacesDirty = true; };
        Guard.SwitchedOff += RemoveEverywhere;
    }

    private static bool IsTarget(InventoryBrowser browser) =>
        !Guard.Disabled && browser.World == Userspace.UserspaceWorld && browser.CanInteract(browser.LocalUser);

    private static State StateOf(InventoryBrowser browser)
    {
        if (!States.TryGetValue(browser, out var state)) States[browser] = state = new State();
        return state;
    }

    // ---- toolbar -------------------------------------------------------------------------------------------------

    // Replaces the game's per-selection toolbar rebuild: the toolbar is built once and only refreshed.
    private static bool OnItemSelectedPrefix(InventoryBrowser __instance, BrowserItem currentItem)
    {
        if (!IsTarget(__instance) || __instance._buttonsRoot.Target == null) return true;
        bool handled = Guard.Run("building the toolbar", () =>
        {
            InventoryTabOverhaul.ThrowIfSimulatingFailure();
            var state = StateOf(__instance);
            if (state.Toolbar is not { IsAlive: true }) state.Toolbar = Toolbar.Build(__instance);
            // Other mods compare against this to decide whether the selection's type changed.
            __instance._lastSpecialItemType.Value = InventoryBrowser.ClassifyItem((currentItem as InventoryItemUI)!);
            state.Toolbar.Refresh();
        });
        return !handled;
    }

    // Runs after other mods' postfixes: anything they added to the button area is tucked away.
    private static void OnItemSelectedPostfix(InventoryBrowser __instance)
    {
        if (!IsTarget(__instance) || !States.TryGetValue(__instance, out var state)) return;
        Guard.Run("tidying the toolbar", () => state.Toolbar?.SweepForeignButtons());
    }

    private static void OnChangesPostfix(InventoryBrowser __instance)
    {
        if (!IsTarget(__instance) || !States.TryGetValue(__instance, out var state)) return;
        Guard.Run("refreshing the toolbar", () =>
        {
            if (state.Toolbar is { IsAlive: true }) state.Toolbar.Refresh();
            var selected = __instance.SelectedItem.Target;
            if (selected != state.LastSelected)
            {
                state.LastSelected = selected;
                state.Details?.Rebuild();
            }
        });
    }

    // ---- sorting and folder colours ------------------------------------------------------------------------------

    // The game adds the folder's tiles here (once from the local cache, again when the cloud answers).
    private static void UpdateDirectoryItemsPostfix(InventoryBrowser __instance)
    {
        if (!IsTarget(__instance)) return;
        Guard.Run("sorting the folder", () =>
        {
            Sorter.Apply(__instance);
            SearchOf(__instance)?.ApplyHere();   // "This folder" search: hide the new tiles that don't match
            Dragging.PrepareTiles(__instance, IsEditing(__instance));
        });
    }

    private static void ProcessItemPostfix(InventoryBrowser __instance, InventoryItemUI item)
    {
        if (!IsTarget(__instance)) return;
        Guard.Run("colouring a folder", () => FolderColors.Apply(item));
    }

    // A few times a second: the toolbar (Save Item depends on what you're holding, Copied! fades), the account, the
    // sidebar (created, removed or redrawn as settings and pins change).
    private static void OnCommonUpdatePostfix(InventoryBrowser __instance)
    {
        if (!IsTarget(__instance) || __instance.World != Userspace.UserspaceWorld) return;
        var state = StateOf(__instance);
        if (++state.Tick % 6 != 0) return;
        Guard.Run("updating the Inventory screen", () =>
        {
            Places.UseAccount(__instance.Engine.Cloud.CurrentUserID);
            if (state.Toolbar is { IsAlive: true }) state.Toolbar.Refresh();
            UpdateSidebar(__instance, state);
            UpdateDetails(__instance, state);
            state.Search?.Tick();
            // A folder move reports progress in the path bar; redraw it about twice a second while one runs (and once after).
            bool moving = FolderMover.Busy(__instance);
            if ((moving && state.Tick % 30 == 0) || moving != state.WasMoving) RedrawPathBar(__instance);
            state.WasMoving = moving;
            state.Details?.RefreshSearch();
            if (state.PlacesDirty)
            {
                state.PlacesDirty = false;
                state.Sidebar?.Rebuild();
                state.Details?.Rebuild();
                if (state.PathChain != null) PathBar.Build(__instance, state.PathChain);
                Sorter.Apply(__instance);
                if (state.ColorsVersion != Places.ColorsVersion)
                {
                    state.ColorsVersion = Places.ColorsVersion;
                    __instance.ReprocessItems();   // recolours folder tiles (ProcessItemPostfix)
                }
            }
        });
    }

    private static void UpdateSidebar(InventoryBrowser browser, State state)
    {
        bool wanted = InventoryTabOverhaul.Config?.GetValue(InventoryTabOverhaul.ShowSidebar) ?? true;
        if (state.Sidebar != null && !state.Sidebar.IsAlive) state.Sidebar = null;
        if (wanted && state.Sidebar == null && browser._swapper.Target != null)
        {
            float width = Math.Clamp(InventoryTabOverhaul.Config?.GetValue(InventoryTabOverhaul.SidebarWidth) ?? 230f, 120f, 600f);
            state.Sidebar = Sidebar.Create(browser, width);
        }
        else if (!wanted && state.Sidebar != null)
        {
            state.Sidebar.Remove();
            state.Sidebar = null;
        }
    }

    private static void UpdateDetails(InventoryBrowser browser, State state)
    {
        bool wanted = InventoryTabOverhaul.Config?.GetValue(InventoryTabOverhaul.ShowDetails) ?? true;
        if (state.Details != null && !state.Details.IsAlive) state.Details = null;
        if (wanted && state.Details == null && browser._swapper.Target != null)
        {
            float width = Math.Clamp(InventoryTabOverhaul.Config?.GetValue(InventoryTabOverhaul.DetailsWidth) ?? 280f, 160f, 600f);
            state.Details = DetailsPanel.Create(browser, width, state.Search ??= new Search(browser));
        }
        else if (!wanted && state.Details != null)
        {
            state.Details.Remove();
            state.Details = null;
        }
    }

    // ---- path bar and navigation -----------------------------------------------------------------------------------

    private static void SetPathPostfix(BrowserDialog __instance, List<string> pathChain)
    {
        if (__instance is not InventoryBrowser browser || !IsTarget(browser)) return;
        Guard.Run("drawing the path bar", () =>
        {
            var state = StateOf(browser);
            state.PathChain = pathChain?.ToList();
            PathBar.Build(browser, state.PathChain);
            state.Sidebar?.Rebuild();   // moves the "you are here" highlight
        });
    }

    private static void OpenPostfix(InventoryBrowser __instance, RecordDirectory directory)
    {
        if (!IsTarget(__instance)) return;
        Guard.Run("remembering a visited folder", () =>
        {
            if (PlaceOf(directory) is { } place) Places.Visit(place);
        });
    }

    // Runs before the folder changes (CurrentDirectory is still the old one): opening a different folder ends a search.
    private static void OpenPrefix(InventoryBrowser __instance, RecordDirectory directory)
    {
        if (!IsTarget(__instance)) return;
        Guard.Run("ending a search", () =>
        {
            SearchOf(__instance)?.OnNavigated(directory);
            Dragging.Clear(__instance);
            if (directory != __instance.CurrentDirectory) Dragging.TickedOf(__instance).Clear();   // ticks belong to one folder
        });
    }

    public static Search? SearchOf(InventoryBrowser browser) =>
        States.TryGetValue(browser, out var state) ? state.Search : null;

    private static void OnDisposePrefix(InventoryBrowser __instance) => States.Remove(__instance);

    // Where a folder is, as a Place (null for an inventory's root, the group list, or the logged-out view).
    public static Place? PlaceOf(RecordDirectory? directory)
    {
        if (directory?.ParentDirectory == null) return null;
        var root = directory.GetRootDirectory();
        if (string.IsNullOrEmpty(root.OwnerId)) return null;
        string path = directory.GetRelativePath(includeRoot: false);
        return string.IsNullOrEmpty(path) ? null : new Place { OwnerId = root.OwnerId, Path = path };
    }

    // Opens a pinned or recent folder: walks its folder names down from the root of the right inventory (yours is
    // already loaded; a group's root is kept once loaded), the way the game reopens the folder you were last in.
    public static void OpenPlace(InventoryBrowser browser, Place place)
    {
        browser.StartTask(async () =>
        {
            var directory = await ResolvePlace(browser, place);
            Guard.Run("opening a sidebar folder", () =>
            {
                if (directory == null)
                {
                    NotificationMessage.SpawnTextMessage($"Folder not found: {place.Path.Replace('\\', '/')}", colorX.Red);
                    return;
                }
                browser._currentOwnerId.Value = place.OwnerId;
                browser.Open(directory, SlideSwapRegion.Slide.Left);
            });
        });
    }

    // The folder a Place stands for (loading folders along the way), or null if it no longer exists.
    public static Task<RecordDirectory?> ResolvePlace(InventoryBrowser browser, Place place)
    {
        var current = browser.CurrentDirectory?.GetRootDirectory();
        RecordDirectory root;
        if (current != null && current.OwnerId == place.OwnerId) root = current;
        else if (place.OwnerId == browser.Cloud.CurrentUserID) root = browser.Engine.Cloud.InventoryRootDirectory;
        else if (!GroupRoots.TryGetValue(place.OwnerId, out root!))
            GroupRoots[place.OwnerId] = root = new RecordDirectory(place.OwnerId, InventoryBrowser.INVENTORY_ROOT, browser.Engine);
        return root.GetSubdirectoryAtPath(place.Path)!;
    }

    // ---- edit mode -----------------------------------------------------------------------------------------------

    public static bool IsEditing(InventoryBrowser browser) => States.TryGetValue(browser, out var state) && state.Editing;

    public static void SetEditing(InventoryBrowser browser, bool editing)
    {
        var state = StateOf(browser);
        if (state.Editing == editing) return;
        state.Editing = editing;
        if (!editing)
        {
            Dragging.Clear(browser);
            Dragging.TickedOf(browser).Clear();
        }
        Dragging.PrepareTiles(browser, editing);
        if (state.PathChain != null) PathBar.Build(browser, state.PathChain);
    }

    public static void RedrawPathBar(InventoryBrowser browser)
    {
        if (States.TryGetValue(browser, out var state) && state.PathChain != null) PathBar.Build(browser, state.PathChain);
    }

    // In edit mode, double-clicking an item doesn't spawn it: a drag that starts right after selecting an item would
    // otherwise count as a double-click. Folders still open, so you can go where you want to drop things.
    // Every folder delete goes through here (the toolbar's Delete and the edit-mode "Delete N"): the folder and
    // everything under it leave Pinned, Recent and the saved colours. Runs before the folder is detached, while its
    // place in the tree is still known.
    private static void DeleteSubdirectoryPrefix(RecordDirectory __instance, RecordDirectory directory)
    {
        if (Guard.Disabled || !__instance.Subdirectories.Contains(directory)) return;
        Guard.Run("forgetting a deleted folder", () =>
        {
            if (PlaceOf(directory) is { } place) Places.ForgetPath(place.OwnerId, place.Path);
        });
    }

    private static bool ItemOpenPrefix(InventoryItemUI __instance) =>
        !(__instance.Item != null && __instance.Browser.Target is InventoryBrowser browser && IsTarget(browser) && IsEditing(browser));

    // ---- switching off -------------------------------------------------------------------------------------------

    // Puts the game's own Inventory screen back in every browser we changed. Guard is already Disabled here, so the
    // patches let the original code run.
    private static void RemoveEverywhere()
    {
        foreach (var (browser, state) in States.ToList())
        {
            if (browser.IsRemoved) continue;
            try
            {
                browser.RunSynchronously(() =>
                {
                    try
                    {
                        state.Sidebar?.Remove();
                        state.Details?.Remove();
                        state.Toolbar?.Remove();
                        browser.SetPath(browser.CurrentDirectory?.GetChainFromRoot().Select(d => d.Name).ToList()!);
                    }
                    catch (Exception ex)
                    {
                        ResoniteModLoader.ResoniteMod.Warn("Could not fully restore the Inventory screen: " + ex.Message);
                    }
                });
            }
            catch { /* best effort */ }
        }
        States.Clear();
    }
}
