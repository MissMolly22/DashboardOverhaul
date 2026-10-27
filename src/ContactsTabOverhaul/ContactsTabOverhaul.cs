using System;
using ContactsTabOverhaul.Patches;
using HarmonyLib;
using ResoniteModLoader;

namespace ContactsTabOverhaul;

// Reorganizes the dash's Contacts screen into folders. Every patch is small and guarded: if the engine has changed
// shape (EngineCheck) or anything throws at runtime (Guard), the mod steps aside and the normal Contacts screen runs.
public class ContactsTabOverhaul : ResoniteMod
{
    internal const string HarmonyId = "molly.ContactsTabOverhaul";

    public override string Name => "ContactsTabOverhaul";
    public override string Author => "Miss-Molly";
    public override string Version => "1.1.0";
    public override string Link => "https://github.com/MissMolly22/ContactsTabOverhaul";

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SimulateFailure = new("simulate_failure",
        "Debug: throw inside the Contacts layout to test the fallback to the normal screen. Turns itself off at every start.",
        () => false);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> InactiveDays = new("inactive_days",
        "Contacts that are offline and haven't been seen online for this many days go in the Inactive folder. 0 turns the folder off.",
        () => 30);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> PersonalSpaceDistance = new("personal_space_distance",
        "Metres: people you've given personal space are hidden while their head is closer than this to yours.", () => 1f);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> BatchLoading = new("batch_loading",
        "Build the contact list over several frames the first time Contacts opens, instead of all at once.", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> LoadBudgetMs = new("load_budget_ms",
        "With batch_loading: milliseconds per frame to spend building contact rows.", () => 3f);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> LogTimings = new("log_timings",
        "Debug: log how long each sort and search takes.", () => false);

    internal static ModConfiguration? Config;

    public override void OnEngineInit()
    {
        Config = GetConfiguration();
        // RML saves every setting, so a fallback test left on would carry into the next session and switch the mod
        // off straight away. The test switch only ever lasts for the session it was turned on in.
        if (Config?.GetValue(SimulateFailure) == true)
        {
            Config.Set(SimulateFailure, false);
            Config.Save();
            Msg("Turned the simulate_failure test setting back off for this session.");
        }

        var missing = EngineCheck.FindMissingMembers();
        if (missing.Count > 0)
        {
            Warn("The engine's Contacts screen has changed, so ContactsTabOverhaul is staying off. Missing: " + string.Join(", ", missing));
            return;
        }

        var harmony = new Harmony(HarmonyId);
        try
        {
            DialogPatches.Apply(harmony);
            PersonalSpace.Start(FrooxEngine.Engine.Current);
            Msg("Patched the Contacts screen.");
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(HarmonyId);
            Error("Failed to patch the Contacts screen; all ContactsTabOverhaul patches were removed: " + ex);
        }
    }
}
