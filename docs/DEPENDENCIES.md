> **Note:** this was written when ArchipelagoTracker was part of the combined Archipelago Tracker Suite, so parts of it also mention the other trackers. They now live in their own repositories: [ArchipelagoTracker](https://github.com/celalberq/ArchipelagoTracker), [Spicy64Tracker](https://github.com/celalberq/Spicy64Tracker) and [TTYDCooking](https://github.com/celalberq/TTYDCooking).

# Dependencies

These are standalone tracker apps, with no dependency on another tracker folder or the
development workspace. Live game logic still uses separately installed tools.

| App / feature | Required on the user's computer |
|---|---|
| Main tracker: room checks and item feed | Windows x64; internet for the room connection. Godot runtime is included. |
| Main tracker: in-logic checks and BK | Archipelago installation with Universal Tracker and matching game APWorlds. Uses Archipelago's bundled Python. |
| Spicy: offline board and notes | Windows x64 with .NET Framework 4.x. |
| Spicy: live discoveries and logic | Archipelago, Universal Tracker, matching Spicy APWorld; network access to the room. |
| TTYD: manual checklist | Windows x64 with .NET Framework 4.x. |
| TTYD: room checks and item-history estimate | Network access to the room; no Universal Tracker required. |
| TTYD: exact local kitchen state | Running compatible Dolphin/TTYD mod, matching seed and slot, installed TTYD APWorld, 64-bit Python 3.13 for that APWorld's reader extension. |

Windows PowerShell is used to discover dependencies and launch the main/Spicy logic workers.
There are no pip packages required for the normal tracker build scripts or unit tests.
Source builds require the Windows .NET Framework compiler and Godot 4.6.2 plus its matching
Windows x64 export template. Formatting tools are optional development tools, not app dependencies.

## How paths work

Resources resolve relative to the EXE. Profiles resolve to AppData or the app's portable folder.
A saved dependency path is tried first. If it no longer exists, discovery checks the app's
portable dependency folders, the system drive's Archipelago folder, registered installations,
standard install locations and PATH. If nothing suitable is found, the app offers a file picker.
No user's account name or development directory is embedded in the release.

For a portable dependency installation, place Archipelago under `Archipelago/` beside the EXE.
The optional TTYD helper also accepts `ttyd.apworld` and `python/python.exe` beside the EXE.
Do not redistribute those external packages without their own required licenses.

Moving an app does not move an external installation. A copied tracker on another computer
needs compatible tools there; it will discover them or ask for their location. Dependency paths
are local preferences, not paths to another tracker. AP room connections do not transfer UT or
APWorld software to the computer.

## Reviewed in 0.1.2-preview

Relative TTYD APWorld paths now resolve from the app root. The helper uses shared discovery
instead of assuming a fixed ProgramData path. Discovery includes a system-drive Archipelago
installation. Copied Dolphin reader licenses/notices are preserved in the local cache.
Regression tests cover a moved app and a stale external path with a portable replacement.
