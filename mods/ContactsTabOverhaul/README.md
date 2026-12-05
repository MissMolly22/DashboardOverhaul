# ContactsTabOverhaul

> **This tab is part of [DashboardOverhaul](../../README.md).** Install **DashboardOverhaul.dll** from its
> [releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest).
> This tab's settings are in the **Contacts** section of DashboardOverhaul's settings page; in its `rml_config` file
> their names start with `contacts.`.

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod that reworks Resonite's
Contacts screen: folders (your own and automatic ones), pins, notes, a cleaner action row, per-person personal space
and nameplate switches, a people list for sessions, and a faster list to open and search.

> **Note:** this is a vibe-coded mod. It was made with [Claude Code](https://claude.com/claude-code), Anthropic's AI
> coding assistant: I described what I wanted and tested every step in-game, and Claude wrote the code.

## Features

**The toolbar** (top of the contact list)

- **Unread messages** (envelope): a red badge counts your unread messages. Click it to show only the contacts who
  sent them; each one drops out of the list once read, and the view ends by itself when nothing is left unread.
  A contact request someone sends you counts as one unread message until you accept or ignore it.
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

- **Gear**: opens a panel with Remove, Ignore request, Ban and Block, the game's own buttons moved out of the way,
  plus two per-person switches:
  - **Personal space**: while that person's head is within 1 m of yours (`personal_space_distance`), their avatar
    and their touch disappear for you; their voice stays. They come back when they step away. See
    [Personal space](#personal-space).
  - **Custom nameplate**: hide just that person's custom nameplate. Their regular name tag, badges and live
    indicator show instead, while everyone else keeps their custom ones.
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

1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) **5.0.4 or newer**.
2. Download `DashboardOverhaul.dll` from [DashboardOverhaul's releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) and put it in `rml_mods` in your Resonite folder.
3. Start Resonite. The log should contain `[ResoniteModLoader/DashboardOverhaul] Patched the Contacts screen.`

**All five tabs, or just this one?** This tab comes two ways:

- **In DashboardOverhaul** (recommended): `DashboardOverhaul.dll` from [its releases](https://github.com/MissMolly22/DashboardOverhaul/releases/latest) has all five
  tab overhauls in one file. Don't want some of them? Switch those tabs off in its settings.
- **On its own**: `ContactsTabOverhaul.dll` from [this tab's releases](https://github.com/MissMolly22/ContactsTabOverhaul/releases/latest),
  if you only want this tab (or a few single tabs) and nothing else.

Use one or the other, never both: the same tab would be changed twice. If you switch to DashboardOverhaul, take any
single-tab DLLs (like `ContactsTabOverhaul.dll`) out of `rml_mods` first; if you switch to single tabs, take
`DashboardOverhaul.dll` out.

Not compatible with other mods that change the Contacts list, such as SmoothContacts or ContactSorter.
ContactsTabOverhaul covers what both of them do. SessionItemModal can stay installed: it uses the session
thumbnail circle, and this mod uses the rest of the tile.

## Settings

Change these in the RML mod settings (for example with [ResoniteModSettings](https://github.com/badhaloninja/ResoniteModSettings))
or in `rml_config/ContactsTabOverhaul.json`.

| Setting | Default | What it does |
|---|---|---|
| `inactive_days` | 30 | Days without activity before a contact goes in the Inactive folder. 0 turns the folder off. |
| `batch_loading` | true | Build the contact list over several frames the first time Contacts opens. |
| `load_budget_ms` | 3 | With `batch_loading`, milliseconds per frame spent building contact rows. |
| `personal_space_distance` | 1 | Metres: people you've given personal space are hidden while their head is closer than this to yours. 0 turns it off. |
| `log_timings` | false | Debug: log how long each sort and search takes. |
| `simulate_failure` | false | Debug: force the fallback to the normal Contacts screen. Turns itself off at every start. |

## How "inactive" is decided

Resonite doesn't tell clients when an offline contact was last online. ContactsTabOverhaul uses the latest of:

- the last time the mod saw the contact online (recorded while you're logged in with the mod installed), and
- the latest message between you and them (kept by Resonite, so this reaches back before the mod was installed).

A contact with neither counts as inactive, and leaves the folder as soon as they're seen online. Contacts who
appear offline (Invisible) can end up in this folder too.

## Personal space

Resonite itself has no personal space setting; this is the mod's own. It uses the same switches as the game's
blocking (rendering and collision for that one person), only while they're close, so their avatar and touch vanish
but you can still hear them.

It works both ways only with people who also have ContactsTabOverhaul. Resonite's mutual block reaches the other
person because your user carries a list their game reads; there's no such list for personal space, so the mod adds a
small temporary slot to your user in each session, named `ContactsTabOverhaul Personal Space`, listing the people
*in that session* you've given space to. Their copy of the mod reads it and gives you the same space back. Anyone in
the session who inspects your user can see that slot. Without the mod on their side, only your view changes.

## Your data

Saved in `%AppData%\ContactsTabOverhaul\<your user ID>.json`, one file per account: folders and who's in them, pins,
colours, collapsed states, notes, personal space and nameplate choices, known headless accounts and last-seen times.
It lives outside the game folder, so it survives uninstalling the mod or reinstalling Resonite. (On Linux under
Proton, `%AppData%` is inside Resonite's Proton prefix.) Contacts are stored by user ID, so username changes don't
matter. If the file can't be read, it's set aside as `*.unreadable-<time>` instead of being overwritten. Nothing is
uploaded anywhere; the only thing others can see is the personal space slot described above, while you're in a
session with someone you've given space to.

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
