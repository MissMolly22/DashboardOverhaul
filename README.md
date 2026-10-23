# ContactFolders

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reorganizes the dash's
Contacts screen into folders, with a pinned folder on top and fast search across everything.

Status: **step 4 of 4** — folders, pinning, automatic Headlesses and Inactive folders, and speed.

- **Headlesses** (below your folders) automatically holds headless server accounts. An account is recognised when
  it's seen running only a headless session, and remembered while it's offline; if it's later seen logged in with a
  normal client it moves back out. Pinning it or putting it in one of your folders takes priority.
- **Speed:** the first time Contacts opens, rows are built a few milliseconds' worth per frame (unread, pinned and
  folder contacts first) instead of all in one frame (`batch_loading`, `load_budget_ms`). Sorting and searching only
  write to rows whose position or visibility actually changes. The game's growing alternate-names list is fixed.
  `log_timings` logs how long each sort and search takes.

- **Pin / Unpin** on the selected contact puts them in **Pinned**, which is always first. A pinned contact shows only
  there; unpinning returns them to the folder they were in.
- **Inactive 30+ days** (bottom of the list, collapsed by default) automatically holds contacts that are offline,
  not pinned, not in one of your folders, and show no activity in the last 30 days (`inactive_days` setting; 0 turns
  it off). Resonite doesn't tell clients when an offline contact was last online, so "activity" is the latest of:
  the mod seeing them online (recorded while you're logged in), and the latest message between you (kept by the
  cloud, so it reaches back before the mod was installed). A contact with neither counts as inactive and leaves the
  folder as soon as they're seen online. Contacts who appear offline (Invisible) can end up here too.

- **+ New folder** at the top of the list creates a folder and opens its editor (rename, ▲/▼ to reorder, Delete
  pressed twice). **Edit** on a folder header opens/closes its editor.
- Click a folder header to collapse or expand it. Collapsed folders still show their online members; expanded folders
  show everyone, online first. The header shows `(online/total online)`.
- Select a contact and press **Folders…** to put them in a folder, move them, or remove them. A contact is in at most
  one folder; contacts in no folder are listed under **Contacts**.
- Searching matches contacts inside folders too, even collapsed ones; folders with no matches are hidden.

## Storage

`<Resonite>/rml_config/ContactFolders/<your user ID>.json`, one file per account. Contacts are stored by user ID, so
renames don't matter. An unreadable file is set aside as `*.unreadable-<time>` rather than overwritten. The model only
talks to `IFolderStore`, so a cloud-synced store can be added later.

## Building

Requires the .NET 10 SDK. The project uses [Remora.Resonite.Sdk](https://github.com/Remora/Remora.Resonite.Sdk)
with `ResoniteTargetModLoader=ResoniteModLoaderStandalone` (classic RML), and builds against publicized assemblies.

```
dotnet build src/ContactFolders
```

`ResoniteInstallOnBuild` copies `ContactFolders.dll` into `<Resonite>/rml_mods/`. Set `ResonitePath` if Resonite is
not in the default Steam folder.

## Safety

- At startup the mod checks that every engine member it uses still exists; if not, it patches nothing and logs why.
- At runtime every patch is guarded; the first error switches the mod off for the session and hands the list back
  to the game. The `simulate_failure` setting (RML mod settings) forces this so the fallback can be tested.

## Credits

Both reference mods are MIT-licensed. ContactFolders replaces them; no code is copied verbatim, but ideas are borrowed:

- [SmoothContacts](https://github.com/MarkN2000/SmoothContacts) by markn2000 (MIT) — the idea of deferring
  `UpdateContactItem` during the first build and creating contact rows over several frames (`ContactLoader`).
- [ContactSorter](https://github.com/lecloutpanda/contactsorter) by LeCloutPanda (MIT) — adding a Pin button to the
  selected contact's actions, and ordering rows through `Slot.OrderOffset`.
