# DashboardOverhaul

All of my Resonite dash tab overhauls in one [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader)
mod: Contacts, Home, Inventory, Settings and Worlds.

> **Note:** this is a vibe-coded mod. It was made with [Claude Code](https://claude.com/claude-code), Anthropic's AI
> coding assistant: I described what I wanted and tested every step in-game, and Claude wrote the code.

| Tab | What it does | Details |
| --- | --- | --- |
| Contacts | Folders, pins, notes, personal space and nameplate switches, a faster list | [ContactsTabOverhaul](mods/ContactsTabOverhaul/README.md) |
| Home | A fixed panel of big everyday facets, fold-out tabs of facets, dock folders | [HomeTabOverhaul](mods/HomeTabOverhaul/README.md) |
| Inventory | A file-explorer layout: toolbar, path bar, sidebar of pinned and recent folders, details panel | [InventoryTabOverhaul](mods/InventoryTabOverhaul/README.md) |
| Settings | A Basic Settings page, search and pins, with every original category in Advanced Settings | [SettingsTabOverhaul](mods/SettingsTabOverhaul/README.md) |
| Worlds | Sidebar folders, favourite hearts on worlds, Public / Published tags on your own worlds | [WorldsTabOverhaul](mods/WorldsTabOverhaul/README.md) |

## Two ways to install

Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) (RML 5.x) first. Then pick
one of these:

- **Everything in one:** put `DashboardOverhaul.dll` in `rml_mods`. All five tabs are on; switch any of them off in
  DashboardOverhaul's mod settings.
- **Only the ones you want:** put the stand-alone DLLs you want in `rml_mods` (`ContactsTabOverhaul.dll`,
  `HomeTabOverhaul.dll`, `InventoryTabOverhaul.dll`, `SettingsTabOverhaul.dll`, `WorldsTabOverhaul.dll`).

Both are built from the same source and behave the same way. Your folders, pins, favourites and notes are kept in
the same place either way, so you can switch between the two at any time.

**If you have both,** the stand-alone mod wins: DashboardOverhaul leaves that tab to it and says so in the log. Remove
the stand-alone DLL to use DashboardOverhaul's copy instead.

## Settings

DashboardOverhaul has one settings page with every tab's settings on it. Each name starts with its tab, so
`inactive_days` from ContactsTabOverhaul is `contacts.inactive_days` here. The settings are described in each tab's
README.

On top of those, one switch per tab: `use_contacts_tab_overhaul`, `use_home_tab_overhaul`,
`use_inventory_tab_overhaul`, `use_settings_tab_overhaul` and `use_worlds_tab_overhaul`. They take effect after a
restart. (Home and Worlds also have their own `home.enabled` and `worlds.enabled`, which work straight away.)

**Moving over from the stand-alone mods:** the first time DashboardOverhaul starts, it copies your settings from their
`rml_config` files, so nothing needs setting up again. It only does this once.

## Building

Needs the .NET 10 SDK and Resonite installed (the path is set in each `.csproj`; pass `-p:ResonitePath=...` if yours
is elsewhere).

```bash
dotnet build DashboardOverhaul.sln -c Release
```

That builds `DashboardOverhaul.dll` and the five stand-alone DLLs, and copies them all into Resonite's `rml_mods`.
Since the stand-alone ones would then win, build just the ones you want to try, or add
`-p:ResoniteInstallOnBuild=false` to build without copying.

## How the repository is laid out

- `mods/<Tab>TabOverhaul/` — each tab overhaul, with its own project, README and history (imported from its own
  repository with `git subtree`).
- `src/DashboardOverhaul/` — the combined mod. It compiles every file under `mods/` with `DASHBOARD_OVERHAUL`
  defined. RML loads only one mod per DLL, so with that defined each tab's mod class derives from
  `DashboardOverhaul.Part` instead of `ResoniteMod` (see `Part.cs`) and DashboardOverhaul runs them all.

To send changes back to a stand-alone repository:

```bash
git subtree push --prefix=mods/ContactsTabOverhaul https://github.com/MissMolly22/ContactsTabOverhaul.git main
```
