using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FrooxEngine;

namespace SettingsTabOverhaul;

// What goes where. The Basic Settings page shows these settings, in this order, each under its usual heading.
// An entry with no field names shows that whole group of settings; otherwise only the named fields.
internal static class Layout
{
    // Path keys for the two new buttons. They're never shown; the labels below are.
    public const string BasicKey = "SettingsTabOverhaul.Basic";
    public const string AdvancedKey = "SettingsTabOverhaul.Advanced";

    // The search results page is [SearchKey, QueryPrefix + text]. It has no button; the search box opens it.
    public const string SearchKey = "SettingsTabOverhaul.Search";
    public const string QueryPrefix = "q:";
    public const string SearchLabel = "Search";

    public const string BasicLabel = "Basic Settings";
    public const string AdvancedLabel = "Advanced Settings";

    // Sorted ahead of every real category (those use small positive offsets), so Basic is first and opens by itself.
    public const long BasicOrder = -1_000_000;
    public const long AdvancedOrder = BasicOrder + 1;

    public sealed record Entry(Type Type, params string[] Fields);

    public static readonly Entry[] Basic =
    [
        new(typeof(AudioVolumeSettings)),
        new(typeof(EarmuffSettings), nameof(EarmuffSettings.EarmuffEnabled)),
        new(typeof(MovementSettings), nameof(MovementSettings.UseSmoothTurn), nameof(MovementSettings.UseHeadDirectionForMovement),
            nameof(MovementSettings.NoClipSpeed)),
        new(typeof(MouseSettings), nameof(MouseSettings.MouseSensitivity)),
        new(typeof(NamePlateSettings)),
        new(typeof(NotificationSettings)),
        new(typeof(GeneralVRSettings), nameof(GeneralVRSettings.UseVRHotswitching)),
        new(typeof(TrackerSettings)),
        new(typeof(DesktopRenderSettings), nameof(DesktopRenderSettings.FieldOfView)),
    ];

    public static bool IsOurs(string? key) => key == BasicKey || key == AdvancedKey;

    // The category a setting type lives in ("Audio", "Devices", ...), from its [SettingCategory].
    public static string? CategoryOf(Type type) => type.GetCustomAttribute<SettingCategoryAttribute>()?.Name;

    // The setting types in a category, in the engine's order: the groups its page shows. (Not filtered by
    // [Category("Hidden")]: every engine setting type has that, to keep it out of the component browser.)
    public static List<Type> TypesIn(string category)
    {
        var types = new List<Type>();
        Settings.GetSettingTypesInCategory(category, types);
        return types;
    }
}
