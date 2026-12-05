# DashboardOverhaul

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reworks five of the dash's
tabs: Contacts, Home, Inventory, Settings and Worlds. It's one DLL; switch any of the five off in its mod settings.

**Uninstalling restores your whole dashboard** to exactly how it was before you installed the mod: your own Home, every
tab in its usual place and order, and the normal colours. Just delete the DLL (see [Uninstalling](#uninstalling)).

> **Note:** this is a vibe-coded mod. The code was written by Claude (the Claude Opus 5.5 model) in
> [Claude Code](https://claude.com/claude-code), Anthropic's AI coding assistant: I described what I wanted and tested
> every step in-game. The code was also checked over by several human programmers for QA.

| Tab | What it does | Details |
| --- | --- | --- |
| Contacts | Folders, pins, notes, personal space and nameplate switches, a faster list | [Contacts](mods/ContactsTabOverhaul/README.md) |
| Home | A fixed panel of big everyday facets, fold-out tabs of facets, dock folders | [Home](mods/HomeTabOverhaul/README.md) |
| Inventory | A file-explorer layout: toolbar, path bar, sidebar of pinned and recent folders, details panel | [Inventory](mods/InventoryTabOverhaul/README.md) |
| Settings | A Basic Settings page, search and pins, with every original category in Advanced Settings | [Settings](mods/SettingsTabOverhaul/README.md) |
| Worlds | Sidebar folders, favourite hearts on worlds, Public / Published tags on your own worlds | [Worlds](mods/WorldsTabOverhaul/README.md) |

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) **5.0.4 or newer**
   (Resonite's .NET 11 update, 2026.11.24, needs at least 5.0.4).
2. Download **DashboardOverhaul.dll** from the [latest release](https://github.com/MissMolly22/DashboardOverhaul/releases/latest)
   and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. All five tabs are on.

To change settings in-game, install [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings).

### All five tabs, or only some?

There are two ways to get these tab overhauls:

- **DashboardOverhaul** (this mod, recommended): all five in one DLL. If there's a tab you'd rather keep as the game
  made it, switch that tab off in the settings (see below).
- **Single tabs**: each tab is also released on its own, as a separate mod, if you only want one or two of them:

| Tab | Download on its own |
| --- | --- |
| Contacts | [ContactsTabOverhaul](https://github.com/MissMolly22/ContactsTabOverhaul/releases/latest) |
| Home | [HomeTabOverhaul](https://github.com/MissMolly22/HomeTabOverhaul/releases/latest) |
| Inventory | [InventoryTabOverhaul](https://github.com/MissMolly22/InventoryTabOverhaul/releases/latest) |
| Settings | [SettingsTabOverhaul](https://github.com/MissMolly22/SettingsTabOverhaul/releases/latest) |
| Worlds | [WorldsTabOverhaul](https://github.com/MissMolly22/WorldsTabOverhaul/releases/latest) |

**Use one or the other, never both.** If `DashboardOverhaul.dll` and a single-tab DLL (like
`InventoryTabOverhaul.dll`) are both in `rml_mods`, that tab gets changed twice and won't work properly. So when you
install DashboardOverhaul, take any single-tab DLLs out of `rml_mods` first, and the other way around.

## Settings

DashboardOverhaul has one settings page, in sections: Contacts, Home, Inventory, Settings, Worlds, and Debug at the
bottom. Each section starts with an **On** switch for that tab:

- **Home** and **Worlds** switch on or off straight away; off puts the normal tab back.
- **Contacts**, **Inventory** and **Settings** switch on or off after a restart.

The rest of each section is that tab's own settings, explained in its page linked above. Leave the Debug section off
unless you're testing something.

## Uninstalling

Delete `DashboardOverhaul.dll` from `rml_mods`. That's all: the next time you start Resonite, the dash and your Home
are back to normal.

None of the mod's changes are ever in the dash's own save. Resonite saves your dash to your cloud account, so each time
it does, the mod hands it the dash as the game made it, and keeps its own things (the new Home, dock folders, new tabs,
the dash colour, the moved Worlds search bar) in saves of its own.

Those, and your contact folders, pins, favourites and notes, are kept, so everything is still there if you install the
mod again.

## For developers

Needs the .NET 10 SDK and Resonite installed (the path is set in the `.csproj`; pass `-p:ResonitePath=...` if yours is
elsewhere).

```bash
dotnet build src/DashboardOverhaul/DashboardOverhaul.csproj -c Release
```

That builds `DashboardOverhaul.dll` and copies it into Resonite's `rml_mods` (add `-p:ResoniteInstallOnBuild=false`
to skip copying).

How the repository is laid out:

- `mods/<Tab>TabOverhaul/` — each tab's code and its own README. Each can also be built as a DLL of its own,
  which is handy for testing one tab on its own; those builds are for development only and aren't released.
- `src/DashboardOverhaul/` — the mod itself. It compiles every file under `mods/` with `DASHBOARD_OVERHAUL` defined.
  RML loads only one mod per DLL, so with that defined each tab's mod class derives from `DashboardOverhaul.Part`
  instead of `ResoniteMod` (see `Part.cs`), and `DashboardOverhaul.cs` runs them all and lays out the settings page.
