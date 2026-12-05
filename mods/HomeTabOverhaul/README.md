# HomeTabOverhaul

> **This tab is part of [DashboardOverhaul](../../README.md).** Install **DashboardOverhaul.dll** from its
> [releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest).
> This tab's settings are in the **Home** section of DashboardOverhaul's settings page; in its `rml_config` file
> their names start with `home.`.

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that rebuilds Resonite's dash
**Home** screen: big everyday facets on top, fold-out tabs of facets below, and a **Dock** tab for rearranging the
dash's dock into folders.

![The new Home: online status, profile, storage, big tiles and batteries on top; below, the tab column, Platform Info with Resonite Events, and Worlds You're In](docs/home.jpg)

> **Note:** this is a vibe-coded mod. It was made with [Claude Code](https://claude.com/claude-code), Anthropic's AI
> coding assistant: I described what I wanted and tested every step in-game, and Claude wrote the code.

## Features

Everything the mod builds is ordinary dash UI (facets, grids, buttons, drivers), so you can rearrange it in **UI Edit
mode** like any other facet.

**First run**

The new Home is a tab of its own, in the Home's place on the dock. Your current Home isn't changed: it's set aside
while the mod is on, and it's your Home again whenever the mod is off or taken out.

**Top of the Home**

- Online status, your profile (log in / out) and storage
- Big tiles: Open Home, Full Body Calibrator, Seated Mode, and **Respawn** (warns you to save your work first; press
  twice)
- Left and right controller and headset batteries (live: a coloured bar, the percentage, and ⚡ while charging)

**Tabs** (the column on the left of the bottom half)

| Tab | What's in it |
|---|---|
| Create | Avatar Creator, New World, Paste from clipboard |
| Streaming/Camera | Camera, Stream Audio, Stream Video |
| Quick Settings | Nameplates, custom nameplates, Freeform Dash, 2FA, Debug, Earmuff, Edit Dash UI, **Dimness**, **Dash Colour** |
| Platform Info | Version, online users, cloud status, and **Resonite Events** |
| Local Mirrors/Tools | Install the **Dash Mirror** (a dock tab), a **local mirror** and a **local light** |
| Dock | The dock editor (see below) |

- In UI Edit mode, **New Tab +** adds a blank tab; the box under the list renames or deletes the open tab. The list
  pages when there are more tabs than fit.
- **Worlds You're In** sits on the right of the bottom half whichever tab is open. It lists the worlds you have open,
  who's hosting and how many people are there; press a world to switch to it, ✕ (twice) to leave it.
- **Dimness** darkens everything you see (0–80 %), like SteamVR's dimming. Only you see it.
- **Dash Colour** tints the background of every dash screen.
- **Install Dash Mirror** adds a dock tab that shows you like a mirror, then turns into **Uninstall Dash Mirror**
  (press twice). Its buttons switch Mirror / Camera, Front / Back (or click the picture) and Near / Normal / Wide.
- **Resonite Events** lists upcoming community events, with the ones happening now in green; press one for its
  description.

**Local mirror and local light**

Spawned in front of you, facing you, in the world you're in. Only you can see them. Grab, scale, duplicate and delete
them like any object. Solid buttons underneath: a hand turns grabbing on (green) and off, a pin makes it follow you
(orange while pinned). The mirror has Low / Medium / High resolution; clicking the light's orb turns it on and off.

**Dock tab: rearranging the dock**

In UI Edit mode:

- ▲ ▼ move a tab along the dock.
- **New Folder +** makes a dock folder. **Into folder / Next folder / Take out** move tabs in and out. A folder is a
  dock tab of its own that shows a big button for each tab inside.
- **New Tab +** makes an empty dock tab to fill with facets.
- Type in a name to rename a tab or folder you made; click its icon or colour swatch to choose a new one.
- **Delete** (press twice) removes a tab or folder you made, or an installed tab; a folder's tabs go back on the
  dock.

Folders, the order (of the dock and of the tabs inside each folder), colours and your tabs are kept through restarts,
in the mod's own save (see [How it's saved](#how-its-saved)). A tab that another mod adds a little after the dash
loads goes back to its place too.

**Sync status**

Once an upload fails, the game shows "Sync Error" in place of the sync status for the rest of the session, even while
other things keep syncing. With the mod on, the status keeps showing what's syncing (or All Synced), and the error
is a small red line along the bottom of it ("Sync error: check the log").

**Desktop UI editing**

In UI Edit mode on desktop, drag a facet to move it, or drag its edge or corner to resize it.

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) **5.0.4 or newer**.
2. Download `DashboardOverhaul.dll` from [DashboardOverhaul's releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/DashboardOverhaul] Patched the dash`.

**All five tabs, or just this one?** This tab comes two ways:

- **In DashboardOverhaul** (recommended): `DashboardOverhaul.dll` from [its releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) has all five
  tab overhauls in one file. Don't want some of them? Switch those tabs off in its settings.
- **On its own**: `HomeTabOverhaul.dll` from [this tab's releases](https://github.com/MissMolly22/HomeTabOverhaul/releases/latest),
  if you only want this tab (or a few single tabs) and nothing else.

Use one or the other, never both: the same tab would be changed twice. If you switch to DashboardOverhaul, take any
single-tab DLLs (like `HomeTabOverhaul.dll`) out of `rml_mods` first; if you switch to single tabs, take
`DashboardOverhaul.dll` out.

## Settings

Change these in the RML mod settings or in `rml_config/HomeTabOverhaul.json`. They apply straight away.

| Setting | Default | What it does |
|---|---|---|
| `enabled` | true | Turns the whole mod on or off. Off: your own Home is back, tabs in dock folders go back on the dock in their own order, the folders, tabs and Dash Mirror the mod made are set aside, and Dash Colour and Dimness switch off. On again: everything comes back as you left it. |
| `home_tabs` | true | Off: one Home page with the game's facets in their usual places and the mod's around them. Each layout keeps its own changes when you switch. |
| `show_dividers` | true | The divider lines between the Home's top, its tabs and the side area. |

## Good to know

- **No cloud items.** Everything on the Home is built by the mod itself or is the game's own. The only thing it
  fetches is the public events list from `https://resonite-communities.com/v1/events` (at most every 15 minutes, while
  the events list is showing).
- **Uninstalling:** just take the DLL out. See below.

## How it's saved

Resonite saves your dash's tabs to your cloud account, and a game without the mod loads that same save. So the mod
keeps everything it makes (the new Home, dock folders, new tabs, the Dash Mirror, the dock order and the dash colour)
in a save of its own, next to the dash's. Each time the game saves your dash, the mod hands it the dash as the game
made it: your own Home in its place, every tab back on the dock in its own order, no dash colour. Then it puts its
own things straight back, so you never see a change.

That means taking the mod out (or playing on a computer without it) always gives you the normal dash and your own
Home, and putting it back brings back the new Home as you left it.

If you used a version from before this was added, the first start moves your setup over: the new Home moves into the
mod's own save, and "Home (old)" becomes your own Home again.

## If a Resonite update breaks it

HomeTabOverhaul is built to fail safely. At startup it checks that every part of the game it relies on is still there;
if not, it applies no changes and logs a warning starting with *"The engine's dash has changed"*. If anything goes
wrong while running, only that part of the mod (the Home, desktop dragging, or the buttons) switches itself off for
the session. What it already built is plain dash UI and keeps working.

## Building from source

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML) and builds against publicized assemblies.

```
dotnet build src/HomeTabOverhaul
```

The build copies `HomeTabOverhaul.dll` into `<Resonite>/rml_mods/`, so close Resonite first. Set `ResonitePath`
if Resonite isn't in the default Steam folder.

## Credits

The events list comes from [resonite-communities.com](https://resonite-communities.com), the same public list the
community events facet uses.

## License

[MIT](LICENSE) © 2026 Miss Molly
