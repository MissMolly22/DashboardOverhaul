# WorldsTabOverhaul

> **This tab is part of [DashboardOverhaul](../../README.md).** Install **DashboardOverhaul.dll** from its
> [releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest).
> This tab's settings are in the **Worlds** section of DashboardOverhaul's settings page; in its `rml_config` file
> their names start with `worlds.`.

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reworks the Worlds tab
of Resonite's dash: a tidier category list with folders, Popular Worlds and Favorite Worlds lists, a favourite heart
on every public world, Public / Published tags on your own worlds, and two extra buttons in the world window.

> **Vibe-coded:** this mod was made with [Claude Code](https://claude.com/claude-code). I described what I wanted and
> tested each change in-game; Claude wrote the code.

## Features

**The category list** (left side of the Worlds tab)

- Rearranged as:
  - **Everything**, **Active Sessions**, **Popular Worlds**
  - **My Worlds** folder: Contacts Sessions, Favorite Worlds, My Created Worlds (the game's "My Worlds"), Group Worlds
  - **Topics and Tags** folder: every other category (Featured, Published Worlds, Headless Sessions, Social, Avatars,
    Games, Art, Tutorials, Educational, Random, and any the game adds later)
  - **Custom Search** (the game's "Custom" button, renamed)
- **Popular Worlds** lists public worlds with the most visits first.
- **Favorite Worlds** lists the worlds you've favourited (see below).
- The list you're on is highlighted in purple. Only one folder is open at a time; a closed folder turns brighter blue
  when the list you're on is inside it.
- Every row has the same icon size and text size.

**World thumbnails**

- **Favourite heart** on every public world, at the left under the host / author line. Click it to add the world to
  Favorite Worlds (the heart turns pink); click again to remove it. A favourite that stops being public keeps its
  heart, so it can still be removed.
- **Public** (green) and **Published** (gold) tags on your own worlds in My Created Worlds. *Public* means anyone can
  open it; *Published* means it's also listed in the Published Worlds category.
- The user counter in the corner uses a green person icon instead of the envelope.

**The world window** (opens when you click a world)

- **Add to Favorite Worlds / Remove from Favorite Worlds**: the same list as the hearts.
- **Set as Cloud Home**: makes this world your cloud home, the one Resonite hosts and loads you into at start-up (the
  same setting as the inventory's "Set as Home"). Press twice to confirm. Like the inventory button, it only shows on
  worlds that can be your cloud home: your own, and those of groups whose worlds you can change.

**Layout**

- The search bar and page buttons sit below the world list instead of above it.
- Moving to another page or searching starts the list at the top. So does opening the tab for the first time.

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) **5.0.4 or newer**.
2. Download `DashboardOverhaul.dll` from [DashboardOverhaul's releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/DashboardOverhaul] Patched the Worlds tab.`

**All five tabs, or just this one?** This tab comes two ways:

- **In DashboardOverhaul** (recommended): `DashboardOverhaul.dll` from [its releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) has all five
  tab overhauls in one file. Don't want some of them? Switch those tabs off in its settings.
- **On its own**: `WorldsTabOverhaul.dll` from [this tab's releases](https://github.com/MissMolly22/WorldsTabOverhaul/releases/latest),
  if you only want this tab (or a few single tabs) and nothing else.

Use one or the other, never both: the same tab would be changed twice. If you switch to DashboardOverhaul, take any
single-tab DLLs (like `WorldsTabOverhaul.dll`) out of `rml_mods` first; if you switch to single tabs, take
`DashboardOverhaul.dll` out.

If you used the earlier PublishedWorldMarks mod, delete `PublishedWorldMarks.dll`; WorldsTabOverhaul includes its tags.

## Settings

Change these in the RML mod settings (for example with [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings))
or in `rml_config/WorldsTabOverhaul.json`.

| Setting | Default | What it does |
|---|---|---|
| `enabled` | true | The whole mod. Off puts the normal Worlds tab back straight away. |
| `show_tags` | true | Show the Public and Published tags on your worlds. |
| `only_my_worlds` | true | Only tag your worlds in My Created Worlds. Off: tag them in every list. |
| `show_hearts` | true | Show the favourite heart on thumbnails. |
| `reorganize_sidebar` | true | Use the rearranged category list (Popular Worlds, Favorite Worlds and the folders). |
| `search_bar_at_bottom` | true | Search bar and page buttons below the list (needs `reorganize_sidebar`). Off moves them back above. |

Every setting takes effect straight away; no restart needed. "Your worlds" means worlds you own, plus worlds of
groups you can manage; other people's worlds in the Group Worlds list aren't tagged.

## How it changes the dash

Resonite saves your dash layout to the cloud. The mod never edits the game's own category buttons: it draws its own
list on top of them each session, and those additions are never saved. Removing the mod brings the normal list back.

Moving the search bar below the list is a real layout change (like rearranging panels yourself in dash edit mode),
so it's kept out of the save: each time the game saves your dash, the mod puts the search bar back above the list for
that moment and moves it down again straight after. The saved dash always has the game's own layout, so removing
the mod leaves nothing behind. If you've arranged those panels yourself, the mod leaves them alone.

## Your data

Favourite worlds are saved in `%AppData%\WorldsTabOverhaul\<your user ID>.json`, one file per account, outside the
game folder, so they survive uninstalling the mod or reinstalling Resonite. (On Linux under Proton, `%AppData%` is
inside Resonite's Proton prefix.) Only the world IDs and names are stored. If the file can't be read, it's set aside
as `*.unreadable-<time>` instead of being overwritten. Nothing is uploaded anywhere.

## If a Resonite update breaks it

At startup the mod checks that every part of the game it relies on is still there; if not, it applies no changes and
logs a warning starting with *"The engine's Worlds tab has changed"*. If anything goes wrong while running, it switches
itself off for the session and the normal Worlds tab comes back. Your favourites file is never touched in either case.

## Building from source

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML) and builds against publicized assemblies.

```
dotnet build src/WorldsTabOverhaul
```

The build copies `WorldsTabOverhaul.dll` into `<Resonite>/rml_mods/`, so close Resonite first. Set `ResonitePath`
if Resonite isn't in the default Steam folder.

## Credits

Icons are Resonite's own, loaded from Resonite's asset server. The green person icon is a recoloured copy of
Resonite's white profile icon, included in the DLL.

## License

[MIT](LICENSE) © 2026 Miss Molly
