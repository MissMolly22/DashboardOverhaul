using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Elements.Core;
using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;
using SkyFrost.Base;

namespace HomeTabOverhaul;

// Keeps the mod out of the dash's cloud save, so taking the mod out leaves the normal dash and the game's own Home.
//
// The game saves the dash's tabs as a Workspace on the screens slot ("Private/RadiantDash/Screens", in the cloud), and
// a game without the mod loads that same save. So:
//   - Everything the mod makes (its Home, dock folders, new tabs, the Dash Mirror) is kept in a Workspace of its own
//     ("Private/HomeTabOverhaul/Dock") on a slot beside the screens slot. Only the mod ever loads it.
//   - While the game runs, the mod's tabs are on the dock, the game's Home is set aside, and the game's tabs may sit in
//     the mod's folders or in the mod's order.
//   - Each time the game saves the dash (Workspace.SaveChanges, which takes the save synchronously), the dash is put
//     back the way the game made it for the length of that call: the mod's tabs go into the mod's slot, tabs in
//     folders go back onto the dock in their own order, the game's Home returns, and the dash colour comes off the
//     game's screens. The mod's own workspace is saved at the same moment; then everything goes back as it was. Nothing
//     is drawn in between, so it never shows.
//   - Switching the mod off ("enabled") does the same, but stays that way until it's switched on again.
// The save is put back the way the game made it even if another part of the mod has hit an error and switched itself
// off. If that ever fails, the save is skipped: the last one, which was clean, stays.
internal static class DashSave
{
    public const string HomeTag = "HomeTabOverhaul.Home";
    private const string HolderName = "HomeTabOverhaul Dock Layout";
    private const string SetAsideName = "HomeTabOverhaul Game Home";
    private const string LayoutPath = "Private/HomeTabOverhaul/Dock";

    private sealed class State(RadiantDash dash, Slot holder, Workspace layout)
    {
        public readonly RadiantDash Dash = dash;
        public readonly Slot Holder = holder;            // the mod's workspace slot (beside the screens slot)
        public readonly Workspace Layout = layout;       // the mod's workspace
        public string? Owner;                            // whose dash it was set up for
        public bool Ready;                               // both workspaces loaded and set up
        public bool CanSave;                             // the mod's layout was loaded, or there was none to load
        public bool Attached;                            // the mod's tabs are on the dock
        public readonly Dictionary<Slot, long> Order = new();   // each game tab's own place on the dock
    }

    private static State? _state;
    private static bool _savingLayout;
    private static Task? _layoutSave;

    public static bool Attached => _state is { Ready: true, Attached: true };

    // ---- Finding things -------------------------------------------------------------------------------------------

    public static Workspace? ScreensWorkspace(RadiantDash dash) => dash.ScreensContainer?.GetComponent<Workspace>();

    // The game's own Home: the screen with the game's Home preset (on the dock, or set aside by the mod).
    public static GridContainerScreen? GameHome(RadiantDash dash) =>
        Dock.ScreensUnder(dash.ScreensContainer).Concat(Dock.ScreensUnder(SetAside(dash)))
            .OfType<GridContainerScreen>().FirstOrDefault(g => g.HasPreset(typeof(HomeScreenInitializer)));

    // The mod's Home: on the dock, in a dock folder, or in the mod's slot while it's switched off.
    public static GridContainerScreen? ModHome(RadiantDash dash)
    {
        var screens = Dock.ScreensUnder(dash.ScreensContainer).Concat(Dock.Foldered(dash));
        if (_state?.Dash == dash) screens = screens.Concat(Dock.ScreensUnder(_state.Holder));
        return screens.OfType<GridContainerScreen>().FirstOrDefault(s => s.Slot.Tag == HomeTag);
    }

    private static Slot? SetAside(RadiantDash dash) => dash.ScreensContainer?.Parent?.FindChild(SetAsideName);

    // The dock order chosen in the Dock tab: the tabs' names, kept on the mod's slot (so in the mod's own save).
    public static string? OrderNames
    {
        get => _state?.Holder.Tag;
        set
        {
            if (_state != null) _state.Holder.Tag = value;
        }
    }

    // A game tab's own place on the dock, noted before the mod first moves it (put back for every save).
    public static void RememberOrder(RadiantDashScreen screen)
    {
        var state = _state;
        if (state is not { Ready: true } || Dock.MadeByMod(screen) || state.Order.ContainsKey(screen.Slot)) return;
        state.Order[screen.Slot] = screen.Slot.OrderOffset;
    }

    // ---- Starting up ----------------------------------------------------------------------------------------------

    // From the first time the dash shows a screen. Makes the mod's workspace beside the screens slot; it loads the
    // mod's saved layout once you're logged in. When both are loaded, the mod's tabs go on the dock (Place).
    public static void Start(RadiantDash dash)
    {
        if (_state != null && _state.Dash == dash && !_state.Holder.IsRemoved) return;
        var container = dash.ScreensContainer;
        if (container?.Parent == null) return;
        container.Parent.FindChild(HolderName)?.Destroy();
        var holder = container.Parent.AddSlot(HolderName);
        var layout = holder.AttachComponent<Workspace>();
        layout.AutosaveDelay.Value = float.MaxValue;   // saved only together with the dash (BeforeSave)
        layout.WorkspacePath.Value = LayoutPath;
        var state = new State(dash, holder, layout);
        _state = state;
        dash.StartTask(async () => await Watch(state));
    }

    private static bool Loaded(Workspace? workspace) =>
        workspace is { IsRemoved: false, IsLoadingWorkspace: false } && workspace.CurrentWorkspacePath != null;

    // Waits for both workspaces, sets up, then keeps an eye out for a different account logging in (both workspaces
    // load that account's dash, which takes the mod's tabs with the old one), and sets up again when it does.
    private static async Task Watch(State state)
    {
        while (_state == state && !state.Dash.IsRemoved && !state.Holder.IsRemoved)
        {
            var screens = ScreensWorkspace(state.Dash);
            bool loaded = Loaded(screens) && Loaded(state.Layout) &&
                          screens!.CurrentWorkspaceOwnerId == state.Layout.CurrentWorkspaceOwnerId;
            if (state.Ready && (!loaded || screens!.CurrentWorkspaceOwnerId != state.Owner))
            {
                ResoniteMod.Msg("The dash is loading again (another account?); setting the Home up again once it has.");
                state.Ready = false;
                state.Attached = false;
                state.CanSave = false;
                state.Order.Clear();
                // The last account's game Home (already in that account's save) mustn't be taken for this one's.
                SetAside(state.Dash)?.DestroyChildren();
            }
            else if (!state.Ready && loaded)
            {
                state.Owner = screens!.CurrentWorkspaceOwnerId;
                state.CanSave = await MaySaveLayout(state);
                if (_state != state || !Loaded(state.Layout)) continue;
                if (!Guard.Home.Run("setting up the dock", () => Place(state))) return;
            }
            for (var i = 0; i < 30; i++) await default(NextUpdate);
        }
    }

    // Saving the mod's workspace replaces what's in the cloud, so it's only done once the saved layout has really been
    // loaded, or the cloud has said there isn't one yet. If it couldn't be read (offline, a cloud hiccup), this
    // session's changes to the mod's tabs aren't saved, and the layout in the cloud is kept as it was.
    private static async Task<bool> MaySaveLayout(State state)
    {
        if (Dock.ScreensUnder(state.Holder).Count > 0) return true;
        var owner = state.Layout.CurrentWorkspaceOwnerId;
        if (string.IsNullOrEmpty(owner)) return false;   // not logged in: nothing to save to
        var result = await state.Layout.LoadWorkspaceFromPath(LayoutPath, owner);
        if (result.State == HttpStatusCode.NotFound)
        {
            // The first save makes the record. The workspace would make a new one (with a new ID) at every save until
            // it's loaded again, leaving copies; given one now, every save updates this one.
            if (state.Layout._currentRecord == null)
                state.Layout._currentRecord = RecordHelper.CreateForObject<FrooxEngine.Store.Record>("Dock", owner, null);
            return true;
        }
        ResoniteMod.Warn($"Couldn't read the saved Home layout ({result.State}); changes to it won't be saved this session.");
        return false;
    }

    // Both workspaces have loaded: move an older version's setup over if there is one, note the game tabs' order, and
    // (unless the mod is switched off) put the mod's tabs on the dock.
    private static void Place(State state)
    {
        var dash = state.Dash;
        if (Dock.ScreensUnder(state.Holder).Count == 0) Upgrade.FromSavedInDash(dash, state.Holder);
        state.Order.Clear();
        foreach (var screen in Dock.ScreensUnder(dash.ScreensContainer).Where(s => !Dock.MadeByMod(s)))
            state.Order[screen.Slot] = screen.Slot.OrderOffset;
        state.Ready = true;
        ResoniteMod.Msg($"The Home layout is loaded ({Dock.ScreensUnder(state.Holder).Count} tab(s) saved).");
        if (HomeTabOverhaul.Active) SwitchOn(dash);
    }

    // ---- On and off -----------------------------------------------------------------------------------------------

    // The mod's tabs onto the dock and the game's Home aside; a first Home is made if there isn't one yet.
    public static void SwitchOn(RadiantDash dash)
    {
        var state = _state;
        if (state is not { Ready: true } || state.Dash != dash || state.Attached) return;
        // First: from here on every save takes whatever of the mod's is on the dock off it again.
        state.Attached = true;
        var container = dash.ScreensContainer!;
        foreach (var screen in Dock.ScreensUnder(state.Holder))
            screen.Slot.SetParent(container, keepGlobalTransform: false);
        var game = GameHome(dash);
        var home = ModHome(dash) ?? HomeBuilder.CreateHome(dash, game);
        if (game != null && game.Slot.Parent == container)
        {
            var aside = SetAside(dash) ?? container.Parent.AddSlot(SetAsideName);
            game.Slot.SetParent(aside, keepGlobalTransform: false);
            game.Hide();
            if (dash.CurrentScreen.Target == game) dash.CurrentScreen.Target = home;
        }
        dash.MarkScreensDirty();
        ResoniteMod.Msg("The new Home and the mod's dock tabs are on the dock.");
        HomeBuilder.EnsureBuilt(home);
        Patches.ScreenPatches.SetUp(dash);
        HomeModes.Apply(dash);
        HomeModes.OpenHome(dash);
    }

    // The dash as it is without the mod: the mod's tabs into its own slot, the game's tabs back on the dock in their
    // own order, the game's Home back. They stay like that until SwitchOn.
    public static void SwitchOff(RadiantDash dash)
    {
        var state = _state;
        if (state is not { Ready: true } || state.Dash != dash || !state.Attached) return;
        var current = dash.CurrentScreen.Target;
        Detach(state, new Undo(), tint: false);
        state.Attached = false;
        if (current == null || current.Slot.IsChildOf(state.Holder)) dash.CurrentScreen.Target = GameHome(dash);
        dash.MarkScreensDirty();
        ResoniteMod.Msg("HomeTabOverhaul is off: the game's Home is back, and the mod's dock tabs are set aside.");
    }

    // ---- The dash as the game made it ----------------------------------------------------------------------------

    // What Detach changed, to put back in reverse order.
    private sealed class Undo
    {
        private readonly List<Action> _steps = new();

        public void Move(Slot slot, Slot parent)
        {
            var oldParent = slot.Parent;
            var oldOrder = slot.OrderOffset;
            slot.SetParent(parent, keepGlobalTransform: false);
            _steps.Add(() =>
            {
                if (slot.IsRemoved || oldParent == null || oldParent.IsRemoved) return;
                slot.SetParent(oldParent, keepGlobalTransform: false);
                if (!slot.OrderOffset_Field.IsDriven) slot.OrderOffset = oldOrder;
            });
        }

        public void Set<T>(IField<T> field, T value)
        {
            if (field.IsDriven || EqualityComparer<T>.Default.Equals(field.Value, value)) return;
            var old = field.Value;
            field.Value = value;
            _steps.Add(() =>
            {
                if (!field.IsRemoved && !field.IsDriven) field.Value = old;
            });
        }

        public void Run()
        {
            for (var i = _steps.Count - 1; i >= 0; i--)
            {
                try { _steps[i](); }
                catch (Exception ex) { ResoniteMod.Warn("Couldn't put part of the dash back after saving: " + ex.Message); }
            }
            _steps.Clear();
        }
    }

    private static void Detach(State state, Undo undo, bool tint = true)
    {
        var dash = state.Dash;
        var container = dash.ScreensContainer!;
        // The game's tabs out of the mod's folders, back onto the dock (in their own place, or else next to the folder).
        foreach (var folder in Dock.ScreensUnder(container).Where(Dock.IsFolder).ToList())
            foreach (var screen in Dock.Inside(folder).Where(s => !Dock.MadeByMod(s)).ToList())
            {
                undo.Move(screen.Slot, container);
                if (!state.Order.ContainsKey(screen.Slot)) undo.Set(screen.Slot.OrderOffset_Field, folder.Slot.OrderOffset + 1);
            }
        // The mod's tabs (and the folders, with any of the mod's tabs in them) into the mod's slot.
        foreach (var screen in Dock.ScreensUnder(container).Where(Dock.MadeByMod).ToList())
            undo.Move(screen.Slot, state.Holder);
        // The game's Home back in its place.
        foreach (var screen in Dock.ScreensUnder(SetAside(dash)).ToList())
            undo.Move(screen.Slot, container);
        // The game's own order.
        foreach (var screen in Dock.ScreensUnder(container))
            if (state.Order.TryGetValue(screen.Slot, out var order)) undo.Set(screen.Slot.OrderOffset_Field, order);
        // No dash colour on the game's screens.
        if (tint) QuickSettings.ClearForSave(Dock.ScreensUnder(container), undo.Set);
    }

    // ---- Saving -----------------------------------------------------------------------------------------------------

    public static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Workspace), nameof(Workspace.SaveChanges), [])
                      ?? throw new MissingMethodException(nameof(Workspace), nameof(Workspace.SaveChanges)),
            prefix: new HarmonyMethod(typeof(DashSave), nameof(BeforeSave)),
            postfix: new HarmonyMethod(typeof(DashSave), nameof(AfterSave)));

    private static bool BeforeSave(Workspace __instance, ref Task __result, out Undo? __state)
    {
        __state = null;
        var state = _state;
        if (state == null) return true;
        // The mod's own workspace saves only along with the dash (below), never on its own (e.g. when the game quits).
        if (__instance == state.Layout)
        {
            if (_savingLayout) return true;
            __result = Task.CompletedTask;
            return false;
        }
        if (!state.Ready || __instance != ScreensWorkspace(state.Dash) || !__instance._unsavedChanges.Value) return true;
        var undo = new Undo();
        try
        {
            if (state.Attached)
            {
                // The order everything is in now, so the next session starts the same way (Dock.RestoreOrder).
                Dock.RememberAll(state.Dash);
                __state = undo;
                Detach(state, undo);
            }
            // (Never an empty layout: the mod's Home is always in it. An empty one would mean it didn't load.)
            if (state.CanSave && Dock.ScreensUnder(state.Holder).Count > 0)
            {
                _savingLayout = true;
                try
                {
                    state.Layout.MarkModified();
                    _layoutSave = state.Layout.SaveChanges();
                }
                finally { _savingLayout = false; }
            }
            return true;
        }
        catch (Exception ex)
        {
            // Never save a half-cleaned dash: put it back and skip this save. The last save, which was clean, stays.
            undo.Run();
            __state = null;
            __instance._unsavedChanges.Value = false;
            __result = Task.CompletedTask;
            ResoniteMod.Error("Couldn't prepare the dash for saving, so this save was skipped: " + ex);
            return false;
        }
    }

    private static void AfterSave(Workspace __instance, ref Task __result, Undo? __state)
    {
        var layoutSave = _layoutSave;
        _layoutSave = null;
        if (__state != null)
        {
            __state.Run();
            // Putting the mod's tabs back isn't a change of yours: it mustn't start another save.
            __instance._unsavedChanges.Value = false;
            _state?.Dash.MarkScreensDirty();
        }
        // When the game quits it waits for the dash's save; the mod's layout is waited for along with it.
        if (layoutSave != null && __result != null) __result = Task.WhenAll(__result, layoutSave);
    }

    // Asks the game to save the dash soon (after the mod has changed something that lives in it).
    public static void SaveSoon(RadiantDash dash) => ScreensWorkspace(dash)?.MarkModified();
}
