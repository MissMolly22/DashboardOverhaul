# SettingsTabOverhaul

> **This tab is part of [DashboardOverhaul](../../README.md).** Install **DashboardOverhaul.dll** from its
> [releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest).
> This tab's settings are in the **Settings** section of DashboardOverhaul's settings page; in its `rml_config` file
> their names start with `settings.`.

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reorganizes Resonite's
Settings screen into **Basic Settings** and a collapsible **Advanced Settings** folder.

![The Settings screen with Basic Settings open and the Advanced Settings folder expanded](docs/settings.jpg)

> **Note:** this is a vibe-coded mod. It was made with [Claude Code](https://claude.com/claude-code), Anthropic's AI
> coding assistant: I described what I wanted and tested every step in-game, and Claude wrote the code.

## Features

**Basic Settings** (opens by default)

The settings most people change, all on one page, each under its usual heading:

- Volume
- Use Earmuff
- Smooth turning and Use head direction for movement
- Noclip speed
- Mouse sensitivity
- Nameplates
- Notifications
- VR hotswitching
- Tracker settings
- Desktop field of view

These are the game's own settings, so changing one here changes it everywhere.

**Pin your own settings**

Every setting has a thumbtack next to its ⋮⋮ handle: green if it's on the Basic Settings page, dim if not. Click it
to add the setting to Basic Settings or take it off. Your list is saved in `%AppData%\SettingsTabOverhaul\basic.json`
(outside the Resonite folder, so it survives reinstalling); delete that file to go back to the list above.

**Search**

Type in the search box (the magnifying glass at the right of the header bar) to see every setting whose name contains the text,
from every category, under "Category · Group" headings. A group whose name matches is shown whole. Clear the box to go
back to the page you were on.

**Advanced Settings** (a folder, collapsed by default)

- Click it to show or hide every original category (Audio, Controls, Devices, … Misc) underneath it. Clicking it
  doesn't change the page you're on.
- Hover over a category to see what's inside it in the **More Information** panel. For example, Misc lists OS
  Settings, Debug and Legacy Features.
- The category buttons are a little shorter than the game's, so the whole list (Basic, Advanced and every category)
  fits above the dash's bottom bar. Change the size with `category_row_height` (see below).

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) **5.0.4 or newer**.
2. Download `DashboardOverhaul.dll` from [DashboardOverhaul's releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/DashboardOverhaul] Patched the Settings screen.`

**All five tabs, or just this one?** This tab comes two ways:

- **In DashboardOverhaul** (recommended): `DashboardOverhaul.dll` from [its releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) has all five
  tab overhauls in one file. Don't want some of them? Switch those tabs off in its settings.
- **On its own**: `SettingsTabOverhaul.dll` from [this tab's releases](https://github.com/MissMolly22/SettingsTabOverhaul/releases/latest),
  if you only want this tab (or a few single tabs) and nothing else.

Use one or the other, never both: the same tab would be changed twice. If you switch to DashboardOverhaul, take any
single-tab DLLs (like `SettingsTabOverhaul.dll`) out of `rml_mods` first; if you switch to single tabs, take
`DashboardOverhaul.dll` out.

Works alongside MonkeyLoader's settings category (it goes in the Advanced folder with the others).

## Settings

Change these in the RML mod settings or in `rml_config/SettingsTabOverhaul.json`.

| Setting | Default | What it does |
|---|---|---|
| `category_row_height` | 52 | Height of the category buttons on the left (the game uses 64), so the whole list fits above the dash's bottom bar. Lower it if you have extra mod categories and the last ones are hidden; 0 leaves the buttons alone. |
| `log_basic_items` | false | Debug: log every item the Basic Settings page is built from (keys, paths and groups). |
| `log_layout` | false | Debug: log the Settings screen's slots and components once, shortly after it first opens. |

## If a Resonite update breaks it

SettingsTabOverhaul is built to fail safely. At startup it checks that every part of the game it relies on is still
there; if not, it applies no changes and logs a warning starting with *"The engine's Settings screen has changed"*.
If anything goes wrong while running, it switches itself off for the session, shows every category again, and the
normal Settings screen comes back the next time it reloads.

If a Basic setting can't be picked out of its group, the whole group is shown instead and the log says which one.

## Building from source

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML) and builds against publicized assemblies.

```
dotnet build src/SettingsTabOverhaul
```

The build copies `SettingsTabOverhaul.dll` into `<Resonite>/rml_mods/`, so close Resonite first. Set `ResonitePath`
if Resonite isn't in the default Steam folder.

## Credits

The approach of wrapping `SettingsDataFeed.Enumerate` to add items to the Settings screen comes from
[MonkeyLoader.GamePacks.Resonite](https://github.com/ResoniteModdingGroup/MonkeyLoader.GamePacks.Resonite)
(LGPL-3.0). No code is copied from it.

## License

[MIT](LICENSE) © 2026 Miss Molly
