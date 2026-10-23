# ContactFolders

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that organizes Resonite's
Contacts screen into folders: your own folders, a Pinned folder on top, and automatic folders for headless servers
and inactive contacts. It also makes the screen faster to open and to search.

## Features

**Your folders**

- **+ New folder** at the top of the list creates a folder and opens its editor: rename it, move it up or down with
  ▲ / ▼, or delete it (press Delete twice). **Edit** on a folder header opens and closes the editor.
- Select a contact and press **Folders…** to put them in a folder, move them, or take them out. A contact is in at
  most one folder. Contacts in no folder are listed under **Contacts**.
- Click a folder header to collapse or expand it. **A collapsed folder still shows its online members**; only offline
  members are hidden. Expanded folders show everyone, online first. Headers show `(online/total online)`.
- Collapsed and expanded states are remembered between sessions.

**Built-in folders**

- **Pinned:** press **Pin** on a contact to keep them at the very top. Unpinning returns them to the folder they were
  in.
- **Headlesses:** headless server accounts are gathered here automatically. An account is recognised when it's seen
  running a headless session and is remembered while offline. It moves back out if it's later seen logged in with a
  normal client.
- **Inactive 30+ days:** at the bottom, collapsed by default. It holds contacts who are offline and show no activity
  in the last 30 days (see [How "inactive" is decided](#how-inactive-is-decided)).

Pinning a contact or putting them in one of your folders always takes priority over the automatic folders.

**Speed and search**

- The first time Contacts opens, contact rows are built a few milliseconds' worth per frame (unread, pinned and
  folder contacts first) instead of all in one frame, so the game doesn't freeze.
- Sorting and searching only touch rows whose position or visibility actually changes.
- Search filters as you type and finds contacts inside folders too, even collapsed ones. Folders with no matches are
  hidden while searching.
- Fixes a game issue where each contact's list of alternate names grows on every status update, slowing search the
  longer the game runs.

## Installation

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) (RML 5.x).
2. Download `ContactFolders.dll` from [Releases](../../releases) and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/ContactFolders] Patched the Contacts screen.`

Not compatible with other mods that change the Contacts list, such as SmoothContacts or ContactSorter. ContactFolders
covers what both of them do.

## Settings

Change these in the RML mod settings (for example with [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings))
or in `rml_config/ContactFolders.json`.

| Setting | Default | What it does |
|---|---|---|
| `inactive_days` | 30 | Days without activity before a contact goes in the Inactive folder. 0 turns the folder off. |
| `batch_loading` | true | Build the contact list over several frames the first time Contacts opens. |
| `load_budget_ms` | 3 | With `batch_loading`, milliseconds per frame spent building contact rows. |
| `log_timings` | false | Debug: log how long each sort and search takes. |
| `simulate_failure` | false | Debug: force the fallback to the normal Contacts screen. |

## How "inactive" is decided

Resonite doesn't tell clients when an offline contact was last online. ContactFolders uses the latest of:

- the last time the mod saw the contact online (recorded while you're logged in with the mod installed), and
- the latest message between you and them (kept by Resonite, so this reaches back before the mod was installed).

A contact with neither counts as inactive, and leaves the folder as soon as they're seen online. Contacts who
appear offline (Invisible) can end up in this folder too.

## Your data

Saved locally in `rml_config/ContactFolders/<your user ID>.json`, one file per account: folders, who's in them, pins,
collapsed states, known headless accounts and last-seen times. Contacts are stored by user ID, so username changes
don't matter. If the file can't be read, it's set aside as `*.unreadable-<time>` instead of being overwritten.
Nothing is uploaded anywhere.

## If a Resonite update breaks it

ContactFolders is built to fail safely. At startup it checks that every part of the game it relies on is still there;
if not, it applies no changes and logs a warning starting with *"The engine's Contacts screen has changed"*. If
anything goes wrong while running, it switches itself off for the session and the normal Contacts screen takes over.
Your folders file is never touched in either case.

## Building from source

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML) and builds against publicized assemblies.

```
dotnet build src/ContactFolders
```

The build copies `ContactFolders.dll` into `<Resonite>/rml_mods/`, so close Resonite first. Set `ResonitePath` if
Resonite isn't in the default Steam folder.

## Credits

ContactFolders replaces two MIT-licensed mods. No code is copied from them, but ideas are borrowed:

- [SmoothContacts](https://github.com/MarkN2000/SmoothContacts) by markn2000: deferring `UpdateContactItem` during
  the first build and creating contact rows over several frames (`ContactLoader`).
- [ContactSorter](https://github.com/lecloutpanda/contactsorter) by LeCloutPanda: adding a Pin button to the selected
  contact's actions, and ordering rows through `Slot.OrderOffset`.

## License

[MIT](LICENSE) © 2026 Miss Molly
