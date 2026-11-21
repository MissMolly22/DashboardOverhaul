using System;
using FrooxEngine;
using HarmonyLib;

namespace HomeTabOverhaul.Patches;

// A grid's preset that has just been removed must not run: when an earlier version's Home is moved over (Upgrade), its
// rebuilt Home loses the game's Home preset, but loading it has already queued the initializer, which would wipe it
// back to the default Home facets.
internal static class PresetPatches
{
    public static void Apply(Harmony harmony)
    {
        var method = AccessTools.DeclaredMethod(typeof(GridContainerPreset), "RunInitializer", [])
                     ?? throw new MissingMethodException(nameof(GridContainerPreset), "RunInitializer");
        harmony.Patch(method, prefix: new HarmonyMethod(typeof(PresetPatches), nameof(BeforeRunInitializer)));
    }

    private static bool BeforeRunInitializer(GridContainerPreset __instance) => !__instance.IsRemoved;
}
