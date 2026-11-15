# DashboardOverhaul

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reworks five of the dash's
tabs: Contacts, Home, Inventory, Settings and Worlds. It's one DLL; switch any of the five off in its mod settings.

> **Note:** this is a vibe-coded mod. It was made with [Claude Code](https://claude.com/claude-code), Anthropic's AI
> coding assistant: I described what I wanted and tested every step in-game, and Claude wrote the code.

| Tab | What it does | Details |
| --- | --- | --- |
| Contacts | Folders, pins, notes, personal space and nameplate switches, a faster list | [Contacts](mods/ContactsTabOverhaul/README.md) |
| Home | A fixed panel of big everyday facets, fold-out tabs of facets, dock folders | [Home](mods/HomeTabOverhaul/README.md) |
| Inventory | A file-explorer layout: toolbar, path bar, sidebar of pinned and recent folders, details panel | [Inventory](mods/InventoryTabOverhaul/README.md) |
| Settings | A Basic Settings page, search and pins, with every original category in Advanced Settings | [Settings](mods/SettingsTabOverhaul/README.md) |
| Worlds | Sidebar folders, favourite hearts on worlds, Public / Published tags on your own worlds | [Worlds](mods/WorldsTabOverhaul/README.md) |

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) (RML 5.x).
2. Download **DashboardOverhaul.dll** from the [latest release](https://github.com/MissMolly22/DashboardOverhaul/releases/latest)
   and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. All five tabs are on.

To change settings in-game, install [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings).

## Settings

DashboardOverhaul has one settings page, in sections: Contacts, Home, Inventory, Settings, Worlds, and Debug at the
bottom. Each section starts with an **On** switch for that tab:

- **Home** and **Worlds** switch on or off straight away; off puts the normal tab back.
- **Contacts**, **Inventory** and **Settings** switch on or off after a restart.

The rest of each section is that tab's own settings, explained in its page linked above. Leave the Debug section off
unless you're testing something.

## Uninstalling

Turn **Home** off first and wait a moment: that puts the normal Home back and returns tabs in dock folders to the dock.
Then delete `DashboardOverhaul.dll` from `rml_mods`.

Your folders, pins, favourites and notes are kept outside the game folder, so they're still there if you install the
mod again.

## Coming from the separate tab overhaul mods

DashboardOverhaul replaces ContactsTabOverhaul, HomeTabOverhaul, InventoryTabOverhaul, SettingsTabOverhaul and
WorldsTabOverhaul. Delete those DLLs from `rml_mods` when you install it.

- Your folders, pins, favourites and notes carry over: they're kept in the same place.
- The first time DashboardOverhaul starts, it copies your settings from the old mods' settings files.
- If one of the old DLLs is still installed, it takes over that tab and DashboardOverhaul leaves it alone, so the two
  never clash. The log says which one to remove.

## For developers

Needs the .NET 10 SDK and Resonite installed (the path is set in the `.csproj`; pass `-p:ResonitePath=...` if yours is
elsewhere).

```bash
dotnet build src/DashboardOverhaul/DashboardOverhaul.csproj -c Release
```

That builds `DashboardOverhaul.dll` and copies it into Resonite's `rml_mods` (add `-p:ResoniteInstallOnBuild=false`
to skip copying).

How the repository is laid out:

- `mods/<Tab>TabOverhaul/` — each tab's code, with its own README and history. These began as separate mods and still
  build as separate DLLs, which is handy for testing one tab on its own.
- `src/DashboardOverhaul/` — the mod itself. It compiles every file under `mods/` with `DASHBOARD_OVERHAUL` defined.
  RML loads only one mod per DLL, so with that defined each tab's mod class derives from `DashboardOverhaul.Part`
  instead of `ResoniteMod` (see `Part.cs`), and `DashboardOverhaul.cs` runs them all and lays out the settings page.
