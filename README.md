# ArchipelagoTracker

A personal, non-commercial hobby project made for fun and for tracking Archipelago playthroughs.

**Based on [ArchipelagoCounter](https://github.com/SimplyBLGDev/ArchipelagoCounter) by
[SimplyBLG](https://github.com/SimplyBLGDev).** This is SimplyBLG's tracker, restructured and
extended, and this repository is a fork of theirs. SimplyBLG kindly gave permission to publish
this modified source and free Windows builds. Their original license and attribution are kept in
[LICENSE.txt](LICENSE.txt). If you like the tracker, go give the original a star.

> [!IMPORTANT]
> **AI disclosure:** this project was built with heavy use of AI coding assistants (mainly OpenAI Codex).
> Most of the code, scripts and documentation were generated or rewritten by AI from my instructions,
> then built, run and checked by me. See [AI assistance](#ai-assistance) below for details.
> It is not an official Archipelago project and is not affiliated with or endorsed by the Archipelago team.

A Windows dashboard for Archipelago multiworld rooms: room checks, an item feed, and per-slot
in-logic checks through Universal Tracker.

## Run

Download the ZIP from [Releases](https://github.com/celalberq/ArchipelagoTracker/releases), extract
the **whole** folder and open `ArchipelagoTracker.exe`. Keep `runtime/` and `data/` with it.

The tracker finds an installed Archipelago automatically. For in-logic checks, install Universal
Tracker and the APWorlds for your games in that installation. No room, player, password, seed or
progress is included; enter your own connection.

## Saves

Your profile is kept in `%APPDATA%/ArchipelagoTrackerSuite/archipelago`, so downloading a new version keeps it.
To make a fully independent copy, create an empty `portable.flag` beside the EXE **before starting it**;
that copy saves to `user-data/` instead.

Moving from the original ArchipelagoCounter? See [Migration](docs/MIGRATION.md).

## Build from source

Windows 10/11 x64, Python 3.11+ for the build scripts, and Godot **4.6.2** with its Windows x64
release template. `scripts/fetch_godot.ps1` downloads the pinned official Godot files into the ignored
`.tools/` folder and checks their SHA-256 hashes (about 1.25 GB).

```powershell
py -3 scripts/build.py --godot "path/to/Godot.exe" --template "path/to/windows_release_x86_64.exe"
py -3 scripts/verify.py
```

## Project layout

```text
apps/archipelago/src/   Godot frontend (from ArchipelagoCounter)
shared/runtime/         Universal Tracker bridge and dependency discovery
data/                   app icon and the Spicy Mycena 64 catalog
scripts/                build, verification, source packaging
tests/                  logic and packaging tests
docs/                   architecture, dependencies, migration, validation, licensing
```

## AI assistance

In keeping with the Archipelago community's expectation that AI use is disclosed:

- **What AI did:** AI coding assistants (mainly OpenAI Codex) wrote most of the code (the shared runtime, the Universal Tracker bridge, build/packaging scripts and tests)
  and most of the documentation, working from my instructions and feedback.
- **What I did:** chose the features, tested the app against my own Archipelago games, reported bugs
  back, and decided what to keep. I am not claiming to have hand-written this code.
- **What was verified:** see [Validation](docs/VALIDATION.md). Builds and offline tests pass; live
  room sync is not fully tested yet.

Treat it as an unofficial preview. Please report problems here, not to the Archipelago or
APWorld developers.

## Related trackers

This tracker used to be part of the Archipelago Tracker Suite. Its sister apps now have their own repositories:

- [Spicy64Tracker](https://github.com/celalberq/Spicy64Tracker): Spicy Mycena 64 room grid and notes
- [TTYDCooking](https://github.com/celalberq/TTYDCooking): Paper Mario: The Thousand-Year Door cooking checklist

## Status and license

Preview release **0.1.2-preview**. See [Validation](docs/VALIDATION.md) for what was tested.

The ArchipelagoCounter terms permit non-commercial use and modification with attribution and are
kept in [LICENSE.txt](LICENSE.txt). This is **not an MIT-licensed project**. Credits and component
licenses are in [Third-party notices](THIRD_PARTY_NOTICES.md) and [Licensing](docs/LICENSING.md).
