> **Note:** this was written when ArchipelagoTracker was part of the combined Archipelago Tracker Suite, so parts of it also mention the other trackers. They now live in their own repositories: [ArchipelagoTracker](https://github.com/celalberq/ArchipelagoTracker), [Spicy64Tracker](https://github.com/celalberq/Spicy64Tracker) and [TTYDCooking](https://github.com/celalberq/TTYDCooking).

# Licensing review

Reviewed 2026-11-15 for this personal, non-commercial hobby project.
The source ZIP and Windows ZIPs include the original terms, credits and dependency notices.

## Verified permissions

- **SimplyBLG's ArchipelagoCounter:** its [published terms](https://github.com/SimplyBLGDev/ArchipelagoCounter#license--attribution)
  explicitly permit non-commercial use and modification if license and attribution are retained.
  This covers the stated personal project purpose. The original text remains in LICENSE.txt.
- **Godot:** [MIT](https://godotengine.org/license/) allows use, modification and redistribution
  with attribution. Its accepted license-page link is included in THIRD_PARTY_NOTICES.md.
- **Archipelago, FarisTheAncient's Universal Tracker fork, Alchav's Archipelago fork and
  jamesbrq's ArchipelagoTTYD:** upstream repository LICENSE files were checked directly and
  contain MIT terms. Copies are retained in docs/licenses/. Installed packages may contain
  additional component licenses; those packages are not redistributed here.
- **Dolphin memory reader:** the installed TTYD APWorld contains its MIT license, copyright
  2017 aldelaro5. A copy is included and the extraction code retains the package notice.
- **TTYDAP:** upstream GPL-3.0 mod code was consulted to understand behavior. Its C++ source
  and game/mod binaries are not included. The tracker reads interoperability state through
  the separately installed MIT memory-reader package.
- **Super Mario Wiki:** current page text is CC BY-SA 4.0; older text has the terms documented
  in its [copyright policy](https://www.mariowiki.com/MarioWiki:Copyrights). Credits, source links,
  changes and the license of adapted recipe material are in THIRD_PARTY_NOTICES.md. The
  wiki's image permissions are separate from its text license.

## Publication status and remaining questions

**Resolved:** asked by email whether the modified source and free Windows
builds could be published on GitHub with the original license and attribution retained,
SimplyBLG agreed and asked that it be published as a fork of the original repository. This
repository is that fork.

The retained app icons have no independently verified artwork source/license. Confirm their
origin or replace them with artwork you own before treating the public asset review as complete.
The full historical revision chain of the recipe reference was not reconstructed; retain
its CC attribution and review any historical text copied into a public release.

The supplied Python conversion contributes organizational inspiration, not bundled Tkinter
code. The Spicy/TTYD interfaces were carried over from supplied local projects. No claim is
made that a blanket MIT license covers the whole suite. Individual notices apply to their
respective components; the inherited non-commercial terms are retained for the main tracker.

A hobby-project description explains the purpose; it does not waive third-party terms.
