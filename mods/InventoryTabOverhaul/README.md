# InventoryTabOverhaul

> **This tab is part of [DashboardOverhaul](../../README.md).** Install **DashboardOverhaul.dll** from its
> [releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest).
> This tab's settings are in the **Inventory** section of DashboardOverhaul's settings page; in its `rml_config` file
> their names start with `inventory.`.

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reworks the Inventory
tab of Resonite's dash along the lines of a desktop file explorer: a tidy toolbar, a breadcrumb path bar, pinned and
recent folders, sorting, search, folder colours, and an edit mode where you drag items and folders around to move and
arrange them.

> **Note:** this is a vibe-coded mod. It was made with [Claude Code](https://claude.com/claude-code), Anthropic's AI
> coding assistant: I described what I wanted and tested every step in-game, and Claude wrote the code.

## Features

**Toolbar** (top of the Inventory)

- Every button is always there, grouped into sections; a button that doesn't apply to what you've selected is greyed
  out instead of disappearing:
  - **Group Inventories** (the game's "Inventories" button)
  - **Save Item**, **Delete**
  - **Equip Avatar**, **Open World**, **Save Avatar**, **Favorite**
  - **Get resrec URL**, **Get resdb URL**, **Make Public**, **Make Private**, **Spawn Facet**, **Create Folder**
- **Favorite** is one button for every kind of favourite (avatar, home world, camera, keyboard, …). Its label follows
  what you've selected ("Favorite Avatar", "Unfavorite Camera"). Items registered through
  [SpecialItemsLib](https://github.com/art0007i/SpecialItemsLib) are included.
- **Get resrec URL** copies the item's record link (the game's "Get URL"); **Get resdb URL** copies the link to its
  asset file. Both work on folders too where there's something to copy.
- **Create Folder** is its own button; the game used to share one button between "Save Held" and "Create Folder".

**Path bar**

- The folders you're in, as a breadcrumb: `⌂ Inventory › Avatars › Cute`. Click any of them to go back up.
- **☆ Pin folder** pins the folder you're in to the sidebar.
- **✎ Edit inventory** turns edit mode on and off (see below).

**Sidebar** (left)

- **Pinned** folders: click to open, ✕ to unpin. Works for group inventories too.
- **Recent** folders you've opened, newest first (optional). Walking down a chain of folders keeps one entry.
- Deleted folders drop off both lists by themselves.

**Right panel**

- **Search**: type a name; every word has to appear in it, in any order. Choose where to look:
  - **This folder**: hides what doesn't match, instantly.
  - **Subfolders too** / **Everywhere**: searches the folder and everything in it, or your whole inventory (or the
    whole group inventory you're in), and shows the matches as normal tiles you can spawn or open.
  - **Filters**: Folders, Avatars, Worlds, Facets, Tools, Gadgets, Photos, Textures, Audio, Video, Other. Turn on any
    number, with or without search text.
  - Shared folders (the cyan ones that point into someone else's inventory) are never searched.
- **Sort**: Default, Alphabetical, File Size, Types, or **Custom** (your own order, see edit mode).
- **Details** of the selected item or folder: type, size, where it is, when it was last changed, public or private.
  For a folder, how many items and folders it holds, counting everything in its subfolders (but not what's inside
  shared links to other people's folders).
- **Rename** items and folders. Renaming or moving a folder with more than 20 items in it (subfolders included) asks
  first in the path bar: it says how many items will move and sync again, with **Confirm** and **Cancel**. Nothing
  changes until you confirm. Your own public folders (ones you made public to share) can't be renamed or moved, and neither can a folder
  with one inside it: other people's links to them would stop working. Shared folders that link into someone else's
  inventory can be renamed and moved freely.
- **Folder colour**: eight colours for your own folders. Public and shared folders keep their cyan colour.

**Edit mode** (✎ Edit inventory in the path bar)

- Every item and folder gets an orange frame and a tick box.
- **Drag** an item or folder onto a folder to move it there: a folder tile, a folder in the path bar (to move up), or
  a pinned or recent folder in the sidebar. The thumbnail follows the pointer, and the folder under it lights up
  green. Where letting go wouldn't move it (a folder in a different inventory, or something that can't be moved, like
  your own public folder), the folder lights up red and the thumbnail shows a red 🚫 sign.
- Messages about moving and renaming ("Can't move that there: …") show in the path bar for a few seconds, rather than
  in front of you in the world.
- **Tick** several things to move them together, or to delete them all with **Delete N** (press twice to confirm;
  ticked folders are deleted with everything in them, the same as the game's Delete button). **Select all** ticks
  everything in the folder (with a "This folder" search, everything that's showing).
- **Search results** work too: drag a result (or several ticked ones) onto a folder, for example one in the sidebar,
  and it moves there from wherever it was; it then leaves the results. To delete, open the item's own folder.
- With **Sort: Custom**, drop on the left or right side of a tile to put things before or after it. On a folder only
  its outer edges do that; its middle still means "move into". Each folder keeps its own order.
- While editing, double-clicking an item doesn't spawn it, and dragging on tiles doesn't scroll (use the scroll wheel
  or thumbstick). Edit mode always starts off when you start Resonite.

## ⚠️ The first "Everywhere" search can take a long time

To search everywhere, the mod has to look inside every folder you own. Folders you've never opened on this computer
have to be fetched from Resonite's servers, one at a time (two in parallel, to go easy on the servers). On a big
inventory the **first** "Everywhere" search can take several minutes; the panel shows *"Searching… N folders
checked"* while it works.

It's a one-time cost:

- Later searches in the same session are instant: the folders stay loaded.
- In later sessions it's much faster: the game keeps a copy of every folder it has loaded on your computer, and the
  search reads those first. That copy belongs to Resonite, so it survives uninstalling or reinstalling the mod.
- You'd only wait that long again after clearing Resonite's cache, or on another computer.

A copy from an earlier session can be slightly out of date (for example, still showing something you deleted on
another computer); opening that folder refreshes it.

## How moving works, and why it's safe

Resonite's cloud has no "move" command: every saved item records which folder it's in. Moving an item changes that
and saves it again, exactly the way the game itself changes an item when you make it public or private. The game then
uploads the change as usual (watch for "All Synced").

Moving or renaming a **folder** is done so that nothing can ever end up without a folder:

1. everything inside is loaded fresh from the cloud,
2. a new folder is made at the destination and the contents are moved into it, one by one,
3. only once every upload has finished, and the cloud confirms the old folder is empty, is the old folder deleted.

If something fails or Resonite is closed part way, nothing is lost: what was moved is in the new folder, the rest is
still in the old one, and the game finishes any pending uploads at your next login. At worst you're left with an old
folder to delete by hand. The path bar shows progress; please keep Resonite open until it says All Synced.

Rules: moves only happen within one inventory (yours, or one group's) and only into folders you can change. Moving
something into a public folder doesn't make it public.

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) **5.0.4 or newer**.
2. Download `DashboardOverhaul.dll` from [DashboardOverhaul's releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) and put it in `rml_mods` in your Resonite
   folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/DashboardOverhaul] Patched the Inventory screen.`

**All five tabs, or just this one?** This tab comes two ways:

- **In DashboardOverhaul** (recommended): `DashboardOverhaul.dll` from [its releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) has all five
  tab overhauls in one file. Don't want some of them? Switch those tabs off in its settings.
- **On its own**: `InventoryTabOverhaul.dll` from [this tab's releases](https://github.com/MissMolly22/InventoryTabOverhaul/releases/latest),
  if you only want this tab (or a few single tabs) and nothing else.

Use one or the other, never both: the same tab would be changed twice. If you switch to DashboardOverhaul, take any
single-tab DLLs (like `InventoryTabOverhaul.dll`) out of `rml_mods` first; if you switch to single tabs, take
`DashboardOverhaul.dll` out.

If you use **BetterInventoryBrowser**, remove it: both mods rebuild the same part of the Inventory and they clash.
InventoryTabOverhaul covers its pinned folders, recent folders, sorting and search.

## Settings

Change these in the RML mod settings (for example with [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings))
or in `rml_config/InventoryTabOverhaul.json`.

| Setting | Default | What it does |
|---|---|---|
| `show_sidebar` | true | Show the Pinned / Recent sidebar on the left. |
| `show_recent` | true | Show the Recent section in the sidebar. |
| `recent_count` | 8 | How many recently opened folders to remember. |
| `sidebar_width` | 230 | Width of the sidebar. |
| `show_details_panel` | true | Show the right panel (search, sort, details, colours). |
| `details_panel_width` | 280 | Width of the right panel. |
| `simulate_failure` | false | Test switch: makes the mod fail on purpose so you can see the normal Inventory come back. Turns itself off at the next start. |

## Your data

Pinned and recent folders, folder colours, custom orders and your sort choice are saved in
`%AppData%\InventoryTabOverhaul\<your user ID>.json`, one file per account, outside the game folder, so they survive
uninstalling the mod or reinstalling Resonite. (On Linux under Proton, `%AppData%` is inside Resonite's Proton
prefix.) They're kept on this computer only: other people never see your folder colours or orders. If the file can't
be read, it's set aside as `*.unreadable-<time>` instead of being overwritten.

Moves, renames and deletes are real changes to your inventory, made through the game's own save and delete.

## Known limits

- There's no undo for moves or deletes.
- Moving between your inventory and a group's isn't supported (it would mean copying, not moving).
- A pinned folder that was deleted somewhere else (another computer, another mod) stays pinned until you click it.
- A moved folder lands at the end of its new folder's custom order.

## If a Resonite update breaks it

At startup the mod checks that every part of the game it relies on is still there; if not, it applies no changes and
logs a warning starting with *"The engine's Inventory screen has changed"*. If anything goes wrong while running, it
switches itself off for the session and the normal Inventory comes back. Your data file is never touched in either
case.

## Building from source

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML) and builds against publicized assemblies.

```
dotnet build src/InventoryTabOverhaul
```

The build copies `InventoryTabOverhaul.dll` into `<Resonite>/rml_mods/`, so close Resonite first. Set `ResonitePath`
if Resonite isn't in the default Steam folder.

## Credits

- [BetterInventoryBrowser](https://github.com/hantabaru1014/BetterInventoryBrowser) by hantabaru1014 and eia485 (MIT):
  the idea for pinned and recent folders, sorting and search in the Inventory.
- [GetItemLink](https://github.com/EIA485/NeosGetItemLink) by EIA485 (MIT): the idea of separate record (resrec) and
  asset (resdb) links, and the cheese icon.
- [FileExplorer](https://github.com/omeryanar/FileExplorer) by omeryanar: inspiration for how it should feel.
- Works alongside [SpecialItemsLib](https://github.com/art0007i/SpecialItemsLib) by art0007i.

Icons are Resonite's own, loaded from Resonite's asset server.

## License

[MIT](LICENSE) © 2026 Miss Molly
