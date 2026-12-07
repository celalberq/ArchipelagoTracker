> **Note:** this was written when ArchipelagoTracker was part of the combined Archipelago Tracker Suite, so parts of it also mention the other trackers. They now live in their own repositories: [ArchipelagoTracker](https://github.com/celalberq/ArchipelagoTracker), [Spicy64Tracker](https://github.com/celalberq/Spicy64Tracker) and [TTYDCooking](https://github.com/celalberq/TTYDCooking).

# Architecture

Three frontends build independently from one repository. Windows Forms renders Spicy/TTYD;
Godot renders the main dashboard. Their layout and game functionality remain intact.

`shared/runtime/Resolve-Dependency.ps1` resolves optional saved choices, portable dependencies,
Windows installation records, standard locations and PATH. Callers show a picker only when
resolution fails. Python candidates must match the Dolphin reader's 64-bit CPython 3.13 ABI.

`shared/native/UserStorage.cs` and Godot `Save.gd` implement the same three profile choices:
explicit test override, portable.flag beside the EXE, otherwise per-app AppData. Installation
resources live under runtime/ and data/; logs, settings, caches and snapshots live in the profile.

The main app starts LogicBridge, which manages one UT process for each configured slot.
Spicy starts one UT process and reads NativeSpicySnapshot's spoiler-safe board projection.
Both use the user's installed APWorld rules. The new app/data root separation is passed explicitly
through the supervisor and Python bridge; neither depends on the original development directory.

TTYD's existing WebSocket client receives completion and item history directly. A Sync followed
by a read-only Get([]) response confirms empty item history (the server omits ReceivedItems when
empty). The optional Dolphin helper verifies seed/slot identity before local stock supersedes
AP estimates. Missing Dolphin data stays labeled as an estimate.

The build copies only allowlisted runtime/data files. Source archives exclude development output,
local profiles, build tools, and binaries. GitHub CI calls the same build/verification commands
used locally; live-room tests are opt-in and never run automatically on GitHub.
