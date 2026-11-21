using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ContactsTabOverhaul.Model;
using Elements.Core;
using FrooxEngine;
using ResoniteModLoader;

namespace ContactsTabOverhaul;

// Personal space: people you've given personal space disappear for you while their head is within
// `personal_space_distance` of yours, and come back when they step away. Their voice stays.
//
// How hiding works: each User has three "locally blocked" flags (rendering, collision, audio) that every renderer,
// collider and audio output checks. The engine sets them in User.UpdateBlocking from your block list; a postfix there
// also sets rendering and collision while that person is in your space (see AfterUpdateBlocking). So their avatar and
// their touch vanish, exactly as with the engine's own blocking, and come back by themselves when we stop.
//
// Both ways, for people who also have this mod: Resonite's mutual block works because your user carries a synced
// `blockUsers` list that the other person's game reads. There's no such list for personal space, so the mod keeps a
// small non-persistent slot on your user ("ContactsTabOverhaul Personal Space") holding the user IDs, among people in
// that session, you've given space to. Their copy of the mod sees their ID there and gives you the same space back.
// Without the mod on their side, it's only your view.
//
// Cost: only "busy" worlds, where someone present has been given space either way, are checked every 200 ms. Every
// other world gets a quick look every 2 s, just to notice such a person arriving. With personal_space_distance at 0
// nothing is checked at all.
internal static class PersonalSpace
{
    private const string MarkerName = "ContactsTabOverhaul Personal Space";
    private const float StepBack = 0.15f;   // metres of slack before someone reappears, so the edge doesn't flicker
    private const int CheckMilliseconds = 200;
    private const int IdleEvery = 10;       // quiet worlds: one check every 10 ticks (2 s)

    // Users currently hidden by personal space. Worlds may update on different threads, hence the locks.
    private static readonly HashSet<User> Hidden = [];
    // Worlds whose last check found someone given space, either way.
    private static readonly HashSet<World> BusyWorlds = [];
    private static bool _started;
    private static bool _markerWarned;

    public static void Start(Engine engine)
    {
        if (_started) return;
        _started = true;
        engine.GlobalCoroutineManager.StartTask(async () =>
        {
            for (int tick = 1; ; tick++)
            {
                await Task.Delay(CheckMilliseconds);
                if (Guard.SocialDisabled)
                {
                    // The mod switched itself off: one last pass gives everyone back and removes our markers.
                    CheckWorlds(engine, everywhere: false);
                    return;
                }
                CheckWorlds(engine, everywhere: tick % IdleEvery == 0 && Distance() > 0f);
            }
        });
    }

    // Re-checks every world straight away (after a gear panel switch changes).
    public static void CheckNow(Engine engine) => CheckWorlds(engine, everywhere: true);

    private static void CheckWorlds(Engine engine, bool everywhere)
    {
        var worlds = new List<World>();
        engine.WorldManager.GetWorlds(worlds);
        lock (BusyWorlds) BusyWorlds.RemoveWhere(w => w.IsDestroyed);
        foreach (var world in worlds)
        {
            if (world.IsUserspace() || world.IsDestroyed) continue;
            bool busy;
            lock (BusyWorlds) busy = BusyWorlds.Contains(world);
            if (busy || everywhere) world.RunSynchronously(() => Check(world));
        }
    }

    private static float Distance() => ContactsTabOverhaul.Config?.GetValue(ContactsTabOverhaul.PersonalSpaceDistance) ?? 1f;

    // User.UpdateBlocking postfix: while someone is in your space, block their rendering and collision locally too.
    // The engine only marks the avatar's components for refresh when its own result changed, so do that here.
    public static void AfterUpdateBlocking(User user)
    {
        lock (Hidden)
        {
            if (!Hidden.Contains(user)) return;
        }
        if (user.IsRenderingLocallyBlocked && user.IsCollisionLocallyBlocked) return;
        user.IsRenderingLocallyBlocked = true;
        user.IsCollisionLocallyBlocked = true;
        user.Root?.Slot.ForeachComponentInChildren((Component c) => c.MarkChangeDirty());
    }

    private static void Check(World world)
    {
        var me = world.LocalUser;
        if (Guard.SocialDisabled)
        {
            // The mod switched itself off: give everyone back and remove our marker.
            List<User> back;
            lock (Hidden) back = world.AllUsers.Where(Hidden.Contains).ToList();
            foreach (var user in back) Unhide(user);
            if (me?.Root?.Slot.FindChild(MarkerName) is { } marker) marker.Destroy();
            return;
        }
        Guard.RunSocial("checking personal space", () =>
        {
            bool busy = CheckWorld(world, me);
            lock (BusyWorlds)
            {
                if (busy) BusyWorlds.Add(world);
                else BusyWorlds.Remove(world);
            }
        });
    }

    // Returns whether anyone here has been given space, either way, so the world keeps being checked often.
    private static bool CheckWorld(World world, User? me)
    {
        string? owner = world.Engine.Cloud.CurrentUserID;
        if (me?.Root == null || owner == null) return false;
        var book = FolderBook.For(owner);
        float distance = Distance();
        bool on = distance > 0f;   // at 0 the feature is off: nobody hidden, nothing shared
        var myHead = me.Root.HeadPosition;
        var mine = new List<string>();
        bool busy = false;

        foreach (var user in world.AllUsers.ToList())
        {
            if (user == me || user.UserID == null) continue;
            bool chosen = on && book.HasPersonalSpace(user.UserID);
            if (chosen) mine.Add(user.UserID);
            bool wanted = chosen || (on && TheyAskedForSpace(user, me.UserID));
            busy |= wanted;
            bool hidden;
            lock (Hidden) hidden = Hidden.Contains(user);
            bool inSpace = false;
            if (wanted && user.Root != null)
            {
                float gap = MathX.Distance(user.Root.HeadPosition, myHead);
                inSpace = gap < distance || (hidden && gap < distance + StepBack);
            }
            if (inSpace && !hidden)
            {
                lock (Hidden) Hidden.Add(user);
                user.UpdateBlocking(isInitial: false);   // our postfix adds the hiding
            }
            else if (!inSpace && hidden)
            {
                Unhide(user);
            }
        }
        lock (Hidden) Hidden.RemoveWhere(u => u.IsRemoved);
        UpdateMarker(me, mine);
        return busy;
    }

    private static void Unhide(User user)
    {
        lock (Hidden) Hidden.Remove(user);
        if (!user.IsRemoved) user.UpdateBlocking(isInitial: false);   // the engine recomputes and refreshes the avatar
    }

    // Another mod user's marker lists the people they've given space to.
    private static bool TheyAskedForSpace(User user, string? myId)
    {
        if (myId == null || user.Root?.Slot.FindChild(MarkerName) is not { } marker) return false;
        string? ids = marker.GetComponent<ValueField<string>>()?.Value.Value;
        return ids != null && ids.Split(',').Contains(myId);
    }

    // Our marker lists only people present in this session, and disappears when there's nobody to list.
    private static void UpdateMarker(User me, List<string> ids)
    {
        try
        {
            var root = me.Root!.Slot;
            var marker = root.FindChild(MarkerName);
            if (ids.Count == 0)
            {
                marker?.Destroy();
                return;
            }
            ids.Sort(StringComparer.Ordinal);
            string value = string.Join(",", ids);
            marker ??= root.AddSlot(MarkerName, persistent: false);
            var field = marker.GetComponentOrAttach<ValueField<string>>();
            if (field.Value.Value != value) field.Value.Value = value;
        }
        catch (Exception ex)
        {
            // A world can refuse changes to your user; then it's just one-way there. Not worth switching the mod off.
            if (!_markerWarned) ResoniteMod.Warn("Couldn't share personal space with other mod users in this world: " + ex.Message);
            _markerWarned = true;
        }
    }
}
