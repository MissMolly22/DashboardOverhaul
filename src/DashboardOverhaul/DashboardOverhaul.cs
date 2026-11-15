using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using ResoniteModLoader;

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

    [AutoRegisterConfigKey]
    private static readonly ModConfigurationKey<bool> UseContacts = new("use_contacts_tab_overhaul",
        "The Contacts tab overhaul: folders, notes and personal space. Takes effect after a restart.", () => true);

    [AutoRegisterConfigKey]
    private static readonly ModConfigurationKey<bool> UseHome = new("use_home_tab_overhaul",
        "The Home tab overhaul: big everyday facets and fold-out tabs. Takes effect after a restart.", () => true);

    [AutoRegisterConfigKey]
    private static readonly ModConfigurationKey<bool> UseInventory = new("use_inventory_tab_overhaul",
        "The Inventory tab overhaul: toolbar, path bar, sidebar and details panel. Takes effect after a restart.", () => true);

    [AutoRegisterConfigKey]
    private static readonly ModConfigurationKey<bool> UseSettings = new("use_settings_tab_overhaul",
        "The Settings tab overhaul: Basic Settings page, search and pins. Takes effect after a restart.", () => true);

    [AutoRegisterConfigKey]
    private static readonly ModConfigurationKey<bool> UseWorlds = new("use_worlds_tab_overhaul",
        "The Worlds tab overhaul: sidebar folders, favourite hearts and world tags. Takes effect after a restart.", () => true);

    [AutoRegisterConfigKey]
    private static readonly ModConfigurationKey<bool> ImportedOldSettings = new("imported_old_settings",
        "Whether the settings of the stand-alone tab overhauls have been copied in.", () => false, internalAccessOnly: true);

    private sealed record Entry(Part Part, ModConfigurationKey<bool> Use);

    private static readonly Entry[] Parts =
    [
        new(new global::ContactsTabOverhaul.ContactsTabOverhaul(), UseContacts),
        new(new global::HomeTabOverhaul.HomeTabOverhaul(), UseHome),
        new(new global::InventoryTabOverhaul.InventoryTabOverhaul(), UseInventory),
        new(new global::SettingsTabOverhaul.SettingsTabOverhaul(), UseSettings),
        new(new global::WorldsTabOverhaul.WorldsTabOverhaul(), UseWorlds),
    ];

    // The parts' own settings are marked [AutoRegisterConfigKey] on their classes, which RML only looks for on this one.
    public override void DefineConfiguration(ModConfigurationDefinitionBuilder builder)
    {
        foreach (var entry in Parts)
            foreach (var key in KeysOf(entry.Part))
                builder.Key(key);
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
            if (config?.GetValue(entry.Use) == false)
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
