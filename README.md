# ContactsTabOverhaul

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reworks Resonite's
Contacts screen: folders (your own and automatic ones), pins, notes, a cleaner action row, a people list for
sessions, and a faster list to open and search.

*Formerly ContactFolders. If you're upgrading from 1.0, see [Upgrading from ContactFolders](#upgrading-from-contactfolders).*

## Features

**The toolbar** (top of the contact list)

- **Unread messages** (envelope): a red badge counts your unread messages. Click it to show only the contacts who
  sent them; each one drops out of the list once read, and the view ends by itself when nothing is left unread.
- **Search** (magnifying glass): shows or hides the search box, which is hidden by default. Search finds contacts
  inside folders too, even collapsed ones.
- **Collapse all** (eye / eye crossed): the eye is the normal mode, where a collapsed folder still shows its online
  people. The crossed eye folds every folder down to its header; click a header to open just that folder.
- **New folder** (folder with a +).

**Folders**

- Create, rename, reorder (▲ / ▼) and delete your own folders with **Edit** on each folder header.
- Every folder, built-in ones included, can be recoloured from **Edit** (nine colours that keep the white text
  readable).
- Click a header to collapse or expand it. A collapsed folder still shows its online people; an expanded one shows
  everyone, online first. Headers show `(online/total online)`.
- Contacts with unread messages are never hidden by a collapsed folder.
- Built-in folders:
  - **Pinned**: always at the top.
  - **Headlesses**: headless server accounts, recognised when seen running a headless session and remembered while
    they're offline.
  - **Offline**: offline contacts that aren't in any other folder (collapsed by default).
  - **Inactive 30+ days**: contacts with no activity in the last 30 days (see
    [How "inactive" is decided](#how-inactive-is-decided)).
- Pinning a contact or putting them in one of your folders always takes priority over the automatic folders.

**The selected contact's buttons**

- **Contact status** (person icon with a badge):

  | Icon | Meaning | Clicking it |
  |---|---|---|
  | White, **+** | Not a contact | Sends a contact request |
  | Yellow, **timer** | You sent a request | Cancels it (press twice) |
  | Purple, **?** | They sent you a request | Accepts it |
  | Green, **✓** | Contacts with each other | Nothing |

- **Gear**: opens a panel with Remove, Ignore request, Ban and Block, the game's own buttons moved out of the way.
- **Thumbtack**: pin or unpin (green when pinned).
- **Clipboard**: opens a notes panel over the messages column for your own private notes about the contact (cyan
  when the contact has a note). Enter finishes; Shift+Enter starts a new line.
- **Folders…**: put the contact in a folder, move them, or take them out.

**Sessions**

- Click a session tile in the middle column to see everyone in that session, present people first. Click a person
  to open their contact page.

**Speed**

- The first time Contacts opens, contact rows are built a few milliseconds' worth per frame (unread, pinned and
  folder contacts first) instead of all in one frame, so the game doesn't freeze.
- Sorting and searching only touch rows whose position or visibility actually changes.
- Fixes a game issue where each contact's list of alternate names grows on every status update.

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) (RML 5.x).
2. Download `ContactsTabOverhaul.dll` from [Releases](../../releases) and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/ContactsTabOverhaul] Patched the Contacts screen.`

Not compatible with other mods that change the Contacts list, such as SmoothContacts or ContactSorter.
ContactsTabOverhaul covers what both of them do. SessionItemModal can stay installed: it uses the session
thumbnail circle, and this mod uses the rest of the tile.

### Upgrading from ContactFolders

Delete `ContactFolders.dll` from `rml_mods` before adding `ContactsTabOverhaul.dll`, or both will load. Your folders,
pins and lists are copied over automatically the first time you open Contacts. Your old mod settings aren't
carried over; set `inactive_days` again if you'd changed it.

## Settings

Change these in the RML mod settings (for example with [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings))
or in `rml_config/ContactsTabOverhaul.json`.

| Setting | Default | What it does |
|---|---|---|
| `inactive_days` | 30 | Days without activity before a contact goes in the Inactive folder. 0 turns the folder off. |
| `batch_loading` | true | Build the contact list over several frames the first time Contacts opens. |
| `load_budget_ms` | 3 | With `batch_loading`, milliseconds per frame spent building contact rows. |
| `log_timings` | false | Debug: log how long each sort and search takes. |
| `simulate_failure` | false | Debug: force the fallback to the normal Contacts screen. Turns itself off at every start. |

## How "inactive" is decided

Resonite doesn't tell clients when an offline contact was last online. ContactsTabOverhaul uses the latest of:

- the last time the mod saw the contact online (recorded while you're logged in with the mod installed), and
- the latest message between you and them (kept by Resonite, so this reaches back before the mod was installed).

A contact with neither counts as inactive, and leaves the folder as soon as they're seen online. Contacts who
appear offline (Invisible) can end up in this folder too.

## Your data

Saved in `%AppData%\ContactsTabOverhaul\<your user ID>.json`, one file per account: folders and who's in them, pins,
colours, collapsed states, notes, known headless accounts and last-seen times. It lives outside the game folder, so
it survives uninstalling the mod or reinstalling Resonite. (On Linux under Proton, `%AppData%` is inside Resonite's
Proton prefix.) Contacts are stored by user ID, so username changes don't matter. If the file can't be read, it's
set aside as `*.unreadable-<time>` instead of being overwritten. Nothing is uploaded anywhere.

## If a Resonite update breaks it

ContactsTabOverhaul is built to fail safely. At startup it checks that every part of the game it relies on is still
there; if not, it applies no changes and logs a warning starting with *"The engine's Contacts screen has changed"*.
If anything goes wrong while running, it switches itself off for the session and the normal Contacts screen takes
over. Your data file is never touched in either case.

## Building from source

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML) and builds against publicized assemblies.

```
dotnet build src/ContactsTabOverhaul
```

The build copies `ContactsTabOverhaul.dll` into `<Resonite>/rml_mods/`, so close Resonite first. Set `ResonitePath`
if Resonite isn't in the default Steam folder.

## Credits

ContactsTabOverhaul replaces two MIT-licensed mods and takes an idea from a third. No code is copied from them:

- [SmoothContacts](https://github.com/MarkN2000/SmoothContacts) by markn2000 (MIT): deferring `UpdateContactItem`
  during the first build and creating contact rows over several frames (`ContactLoader`).
- [ContactSorter](https://github.com/lecloutpanda/contactsorter) by LeCloutPanda (MIT): adding a Pin button to the
  selected contact's actions, and ordering rows through `Slot.OrderOffset`.
- [SessionItemModal](https://github.com/art0007i/SessionItemModal) by art0007i (MIT-0): opening something from a
  session tile in the Contacts screen, which led to the people panel.

Icons are Resonite's own, loaded from Resonite's asset server, except the thumbtack, which is drawn for this mod and
included in the DLL.

## License

[MIT](LICENSE) © 2026 Miss Molly
