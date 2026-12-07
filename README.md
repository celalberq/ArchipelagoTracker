# Archipelago Tracker Suite

A personal, non-commercial hobby project made for fun and for tracking Archipelago playthroughs.

**Based on [ArchipelagoCounter](https://github.com/SimplyBLGDev/ArchipelagoCounter) by
[SimplyBLG](https://github.com/SimplyBLGDev).** The main ArchipelagoTracker app is SimplyBLG's
tracker, restructured and extended, and this repository is a fork of theirs. SimplyBLG kindly gave
permission to publish this modified source and free Windows builds. Their original license and
attribution are kept in [LICENSE.txt](LICENSE.txt). If you like the main tracker, go give the
original a star.

> [!IMPORTANT]
> **AI disclosure:** this project was built with heavy use of AI coding assistants (mainly OpenAI Codex).
> Most of the code, scripts and documentation were generated or rewritten by AI from my instructions,
> then built, run and checked by me. See [AI assistance](#ai-assistance) below for details.
> It is not an official Archipelago project and is not affiliated with or endorsed by the Archipelago team.

Three standalone Windows trackers with the original Godot and Windows Forms interfaces,
a shared runtime layer, automatic dependency discovery, and clean release packaging.

| Download | What it does |
|---|---|
| ArchipelagoTracker | Multi-game dashboard, room checks, item feed, per-slot Universal Tracker reachability |
| Spicy64Tracker | Spicy Mycena 64 room grid, spoiler-safe discoveries, notes, live UT indicators |
| TTYDCooking | Cooking checklist, recipe queue, game-version filters, direct AP sync, optional Dolphin stock verification |

## Run

Extract the **entire** Windows ZIP and open its EXE. Keep `runtime/` and `data/` with it.
The main app and Spicy automatically find an installed Archipelago runtime. Install Universal
Tracker and the relevant APWorlds in that installation. TTYD's direct room connection does not
need UT; its optional Dolphin reader needs 64-bit Python 3.13 and the installed TTYD APWorld.

No personal room, player, password, seed, or progress is included. Enter your own connection.
These apps never register game checks merely because you tick an offline recipe or edit a note.
The main dashboard's explicit room-command interface remains available, as in the original.

## Saves and duplicate downloads

Default profiles are `%APPDATA%/ArchipelagoTrackerSuite/archipelago`, `spicy`, and `ttyd`.
Replacing the downloaded files preserves your profile. To make a completely independent copy,
create an empty `portable.flag` beside the EXE **before starting it**. That copy uses `user-data/`.
Moving a portable copy moves its saves; normal profiles stay on the computer.

For testing, `TRACKER_SUITE_DATA` overrides the profile parent directory. It is optional.
Neither original application folder is read for saves or modified automatically. Import old
Spicy notes and TTYD progress with their existing Import buttons. Main-tracker migration is
covered in [Migration](docs/MIGRATION.md).

## Build from source

Windows 10/11 x64; Python 3.11+ for build scripts; Windows .NET Framework compiler for the
native apps; Godot **4.6.2** and its Windows x64 release template for the main tracker.
There are no pip dependencies for these build or unit-test scripts.

```powershell
# Native apps only:
py -3 scripts/build.py --app spicy
py -3 scripts/build.py --app ttyd

# All three (paths are your own downloaded tools):
py -3 scripts/build.py --godot "path/to/Godot.exe" --template "path/to/windows_release_x86_64.exe"

# Unit tests and fresh-ZIP smoke tests:
py -3 scripts/verify.py

# Clean source distribution:
py -3 scripts/package_source.py
```

Alternatively `scripts/fetch_godot.ps1` downloads the pinned official editor/templates into
ignored `.tools/` and verifies their published SHA-256 checksums. It downloads approximately
1.25 GB because Godot distributes all export templates together. `.github/workflows/windows.yml`
runs the build and offline verification before uploading artifacts.

## Project layout

```text
apps/archipelago/src/   existing Godot frontend
apps/spicy/src/         existing native Spicy frontend
apps/ttyd/src/          existing native cooking frontend
shared/native/         dependency discovery bridge and profile storage
shared/runtime/        UT bridge, discovery, Dolphin helper
data/                  read-only game catalogs and icons
scripts/               builds, verification, source packaging
tests/                 logic, rendering, packaging and opt-in live checks
docs/                  setup, architecture, migration, validation, licensing
```

Build outputs and tests stay in ignored `build/` and `dist/`. Packages are assembled from an
allowlist; the development workspace, dependency installations, and user profiles are never copied.

## AI assistance

In keeping with the Archipelago community's expectation that AI use is disclosed:

- **What AI did:** AI coding assistants (mainly OpenAI Codex) wrote most of the new code (the
  shared runtime, the Universal Tracker bridge, the Spicy and TTYD integrations, build/packaging
  scripts and tests) and most of the documentation, working from my instructions and feedback.
- **What I did:** chose the features, tested the apps against my own Archipelago games, reported bugs
  back, and decided what to keep. I am not claiming to have hand-written this code.
- **What was verified:** see [Validation](docs/VALIDATION.md). Builds and offline tests pass; live
  room sync and Dolphin verification are not fully tested yet.
- **Upstream work is not mine:** the original ArchipelagoCounter by SimplyBLG and the other credited
  projects remain the work of their authors (see [Third-party notices](THIRD_PARTY_NOTICES.md)).

Treat it as an unofficial preview. Please report problems here, not to the Archipelago or
APWorld developers.

## Status and license

Preview release **0.1.2-preview**. See [Validation](docs/VALIDATION.md) for exactly what was tested.
The project structure is inspired by the supplied native Python conversion; the working
C#/Godot integrations are retained rather than replacing them with its partial UT snapshot importer.

The upstream ArchipelagoCounter terms permit non-commercial use/modification with attribution
and are retained in [LICENSE.txt](LICENSE.txt). This is **not an MIT-licensed project**.
Credits and component licenses are listed in [Third-party notices](THIRD_PARTY_NOTICES.md).
Some asset/revision provenance remains unverified: read [Licensing](docs/LICENSING.md) before
publishing a public repository. No third-party APWorlds, ROMs, emulator binaries, or Python installation
are included.

Dependency requirements and folder discovery are documented in [Dependencies](docs/DEPENDENCIES.md).
