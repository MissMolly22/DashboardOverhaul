using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using ResoniteModLoader;
using Contacts = global::ContactsTabOverhaul.ContactsTabOverhaul;
using Home = global::HomeTabOverhaul.HomeTabOverhaul;
using Inventory = global::InventoryTabOverhaul.InventoryTabOverhaul;
using Settings = global::SettingsTabOverhaul.SettingsTabOverhaul;
using Worlds = global::WorldsTabOverhaul.WorldsTabOverhaul;

namespace DashboardOverhaul;

// All of Miss-Molly's tab overhauls in one mod: Contacts, Home, Inventory, Settings and Worlds. Each one is built from
// the same source as its stand-alone mod (see mods/), runs exactly as it would on its own, and can be switched off here.
// If a tab overhaul is also installed as its own mod, that one wins and DashboardOverhaul leaves that tab alone, so the
// two never patch the same screen twice.
public class DashboardOverhaul : ResoniteMod
{
    public override string Name => "DashboardOverhaul";
    public override string Author => "Miss-Molly";
    public override string Version => "1.0.0";
    public override string Link => "https://github.com/MissMolly22/DashboardOverhaul";

    internal static DashboardOverhaul? Instance;

    // Switches for the tabs that can only be turned on or off at startup. Home and Worlds don't need one: their own
    // "enabled" setting works straight away, and turning it off is also what tidies the dash up before removing them.
    private const string AfterRestart = "takes effect after a restart";

    private static readonly ModConfigurationKey<bool> UseContacts = new("use_contacts_tab_overhaul", null, () => true);
    private static readonly ModConfigurationKey<bool> UseInventory = new("use_inventory_tab_overhaul", null, () => true);
    private static readonly ModConfigurationKey<bool> UseSettings = new("use_settings_tab_overhaul", null, () => true);

    private static readonly ModConfigurationKey<bool> ImportedOldSettings = new("imported_old_settings",
        "Whether the settings of the stand-alone tab overhauls have been copied in.", () => false, internalAccessOnly: true);

    private sealed record Entry(Part Part, ModConfigurationKey<bool>? Use);

    private static readonly Entry[] Parts =
    [
        new(new Contacts(), UseContacts),
        new(new Home(), null),
        new(new Inventory(), UseInventory),
        new(new Settings(), UseSettings),
        new(new Worlds(), null),
    ];

    // The settings page, top to bottom. ResoniteModSettings lists settings in the order they are defined and shows each
    // one's description as its label, so this decides both the order and the wording. Headers are settings with no
    // value (dummy), which ResoniteModSettings shows as a line of text; so are the lines between sections. The
    // stand-alone mods keep their own wording.
    private static readonly Row[] Layout =
    [
        Header("contacts", "Contacts", "folders, notes and personal space"),
        Setting(UseContacts, "On", AfterRestart),
        Setting(Contacts.InactiveDays, "Inactive folder after (days)", "offline this long; 0 turns the folder off"),
        Setting(Contacts.PersonalSpaceDistance, "Personal space distance (metres)", "hides people closer than this"),
        Setting(Contacts.BatchLoading, "Build the list a bit at a time", "the first time Contacts opens"),
        Setting(Contacts.LoadBudgetMs, "Time per frame for that (ms)"),

        Line("home"),
        Header("home", "Home", "big facets and fold-out tabs"),
        Setting(Home.Enabled, "On", "off puts the normal Home back"),
        Setting(Home.ShowTabs, "Tabs on the Home", "off: one page, the game's facets in their usual places"),
        Setting(Home.ShowDividers, "Divider lines"),

        Line("inventory"),
        Header("inventory", "Inventory", "toolbar, path bar, sidebar and details"),
        Setting(UseInventory, "On", AfterRestart),
        Setting(Inventory.ShowSidebar, "Sidebar", "pinned and recent folders, on the left"),
        Setting(Inventory.SidebarWidth, "Sidebar width"),
        Setting(Inventory.ShowRecent, "Recent folders in the sidebar"),
        Setting(Inventory.RecentCount, "How many recent folders"),
        Setting(Inventory.ShowDetails, "Details panel", "sorting, details and folder colours, on the right"),
        Setting(Inventory.DetailsWidth, "Details panel width"),

        Line("settings"),
        Header("settings", "Settings", "Basic Settings page, search and pins"),
        Setting(UseSettings, "On", AfterRestart),
        Setting(Settings.CategoryRowHeight, "Category button height", "the game's is 64; 0 leaves them alone"),

        Line("worlds"),
        Header("worlds", "Worlds", "folders, favourites and world tags"),
        Setting(Worlds.Enabled, "On", "off puts the normal Worlds tab back"),
        Setting(Worlds.ReorganizeSidebar, "Folders in the sidebar", "with Popular and Favorite Worlds"),
        Setting(Worlds.SearchBarAtBottom, "Search bar below the list", "needs folders in the sidebar"),
        Setting(Worlds.ShowHearts, "Favourite hearts on worlds"),
        Setting(Worlds.ShowTags, "Public and Published tags on your worlds"),
        Setting(Worlds.OnlyMyWorlds, "Only tag them in My Created Worlds"),

        Line("debug"),
        Header("debug", "Debug", "for testing; leave these off"),
        Setting(Contacts.SimulateFailure, "Contacts: test the fallback", "turns itself off at the next start"),
        Setting(Contacts.LogTimings, "Contacts: log sort and search times"),
        Setting(Inventory.SimulateFailure, "Inventory: test the fallback", "turns itself off at the next start"),
        Setting(Settings.LogBasicItems, "Settings: log the Basic Settings items"),
        Setting(Settings.LogLayout, "Settings: log the screen's layout once"),
    ];

    private sealed record Row(ModConfigurationKey Key, string Label);

    private const string HeaderColor = "#f5c56b";
    private const string HintColor = "#a0a0a0";
    private const string LineColor = "#5a5a5a";

    private static Row Header(string id, string title, string hint) =>
        new(Dummy("section." + id), $"<b><color={HeaderColor}>{title}</color></b>{Hint(hint)}");

    // A thin line between sections: a row of dashes, which the label shrinks to fit the width of the page.
    private static Row Line(string id) => new(Dummy("line." + id), $"<color={LineColor}>{new string('—', 60)}</color>");

    // Each setting is a bullet under its section's header.
    private static Row Setting(ModConfigurationKey key, string label, string? hint = null) =>
        new(key, "    •  " + label + Hint(hint));

    private static ModConfigurationKey Dummy(string name) => new ModConfigurationKey<Elements.Core.dummy>(name, null);

    private static string Hint(string? hint) => hint == null ? "" : $"  <size=75%><color={HintColor}>{hint}</color></size>";

    private static readonly MethodInfo? SetDescription = AccessTools.PropertySetter(typeof(ModConfigurationKey), "Description");

    public override void DefineConfiguration(ModConfigurationDefinitionBuilder builder)
    {
        foreach (var row in Layout)
        {
            SetDescription?.Invoke(row.Key, [row.Label]);
            builder.Key(row.Key);
        }
        // A setting added to a tab but not to the layout above still shows, at the end, with its own description.
        var placed = new HashSet<ModConfigurationKey>(Layout.Select(row => row.Key));
        foreach (var entry in Parts)
            foreach (var key in KeysOf(entry.Part).Where(key => !placed.Contains(key)))
                builder.Key(key);
        builder.Key(ImportedOldSettings);
    }

    private static IEnumerable<ModConfigurationKey> KeysOf(Part part) =>
        AccessTools.GetDeclaredFields(part.GetType())
            .Where(field => field.IsStatic && field.GetCustomAttribute<AutoRegisterConfigKeyAttribute>() != null)
            .Select(field => field.GetValue(null))
            .OfType<ModConfigurationKey>();

    public override void OnEngineInit()
    {
        Instance = this;
        var config = GetConfiguration();
        if (config != null) ImportOldSettings(config);

        foreach (var entry in Parts)
        {
            var part = entry.Part;
            if (entry.Use != null && config?.GetValue(entry.Use) == false)
            {
                Msg($"{part.Name} is switched off in DashboardOverhaul's settings.");
                continue;
            }
            if (ModLoader.Mods().Any(mod => mod != this && mod.Name == part.Name))
            {
                Warn($"{part.Name} is also installed as its own mod, so DashboardOverhaul leaves that tab to it. " +
                     $"Remove {part.Name}.dll from rml_mods to use DashboardOverhaul's copy instead.");
                continue;
            }
            try
            {
                part.OnEngineInit();
            }
            catch (Exception ex)
            {
                // Each part already backs out of its own patches when it fails; this is the last line for anything else.
                string harmonyId = "molly." + part.Name;
                new Harmony(harmonyId).UnpatchAll(harmonyId);
                Error($"{part.Name} failed to start and was switched off; the other tabs are unaffected: " + ex);
            }
        }
    }

    // The first time DashboardOverhaul runs, copy in what people had set in the stand-alone mods' rml_config files, so
    // moving to the combined mod keeps their settings. Inside DashboardOverhaul each setting's name has the part's prefix
    // ("contacts.inactive_days"); in the stand-alone file it is the bare name ("inactive_days").
    private static void ImportOldSettings(ModConfiguration config)
    {
        if (config.GetValue(ImportedOldSettings)) return;
        int imported = 0;
        foreach (var entry in Parts)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "rml_config", entry.Part.Name + ".json");
            if (!File.Exists(path)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                if (!document.RootElement.TryGetProperty("values", out var values)) continue;
                foreach (var key in KeysOf(entry.Part))
                {
                    string oldName = key.Name[(key.Name.IndexOf('.') + 1)..];
                    if (!values.TryGetProperty(oldName, out var value)) continue;
                    try
                    {
                        object? typed = value.Deserialize(key.ValueType());
                        if (typed == null || !key.Validate(typed)) continue;
                        config.Set(key, typed, "import");
                        imported++;
                    }
                    catch (Exception ex)
                    {
                        Warn($"Could not copy {oldName} from {Path.GetFileName(path)}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Warn($"Could not read {Path.GetFileName(path)} to copy its settings: {ex.Message}");
            }
        }
        config.Set(ImportedOldSettings, true);
        config.Save();
        if (imported > 0) Msg($"Copied {imported} settings from the stand-alone tab overhauls' settings files.");
    }
}
