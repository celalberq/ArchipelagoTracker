> **Note:** this was written when ArchipelagoTracker was part of the combined Archipelago Tracker Suite, so parts of it also mention the other trackers. They now live in their own repositories: [ArchipelagoTracker](https://github.com/celalberq/ArchipelagoTracker), [Spicy64Tracker](https://github.com/celalberq/Spicy64Tracker) and [TTYDCooking](https://github.com/celalberq/TTYDCooking).

# Validation — 0.1.2-preview

Reviewed on Windows x64 on 2026-11-15.

- Removed source comments/docstrings and expanded formatting across C#, Python, GDScript
  and PowerShell. Required license notices remain in documentation.
- All three apps compile/export successfully. All PowerShell scripts parse successfully.
- 34 Python tests pass, including moved folders, stale dependency paths, and cached reader notices.
- Native Spicy rendering, TTYD self-tests/rendering, and main-tracker fresh startup pass.
- ZIPs extract and launch from an unrelated working directory with separate test profiles;
  packaged resources remain unchanged during execution.
- Release source scan found no personal account paths or player slots.
- Installed Archipelago discovery succeeds after the installation moved to the system-drive folder.
- A read-only live test started the installed runtime, but the supplied room port refused the
  connection. The room API reported the same port. No successful live sync or Dolphin
  verification is claimed for this release; playtesting remains needed when the room is available.
- Original application folders and Stream Deck settings were not edited in this review.

# Previous validation — 0.1.1-preview

Tested on Windows x64 on 2026-11-15: 31 Python tests, native Spicy rendering,
TTYD self-tests including blocked queue messaging, and fresh main-tracker startup passed.
Fresh ZIP extraction, unrelated working directory, separate profiles and unchanged application
resources passed. This update was not retested against the live room or Dolphin.

Spicy BK now requires zero reachable checks AND zero reachable unexplored loading zones.
Unknown entrance data does not assert BK. The main tracker displays zones separately from
the check count, with entrance names in a tooltip. TTYD's shop-only BK rule is retained.

TTYD keeps the local kitchen delivery requirement: ingredients alone do not unlock cooking.
Blocked cards and queued recipes now explain that the Contact Lens must be handed to Zess T.
The relevant upstream behavior is documented in
[TTYDAP Rogueport events](https://github.com/jamesbrq/TTYDAP/blob/main/rel/subrels/gor/source/gor_01.cpp).

## Previous release validation — 0.1.0-preview

Tested on Windows x64 on 2026-11-14. Existing app folders and the supplied Python conversion
were not modified. Hashes of 105 original source/application/configuration files matched the
pre-work baseline after completion.

## Offline and packaging

- 29 Python tests passed: UT projection, boss logic, snapshot adaptation, catalog counts,
  clean defaults, source allowlist and distribution structure.
- Native Spicy rendering harness passed: 46 displayed rooms, discovery mapping, physical-room
  colors, stale-feed clearing, remembered settings and notes. The catalog retains all 52 physical
  entrance rows while the established UI displays its original 46-tile selection.
- TTYD built-in checks passed: 86 outputs, 57 AP cooking checks, version filters, queue-related
  model behavior, backup compatibility, connection parsing, item-stream ordering, source selection,
  stale/mismatched Dolphin data rejection and native rendering.
- Added regression coverage for empty-inventory synchronization via Sync/Get([]), preserving
  nonempty history and ignoring unsolicited completion barriers.
- Fresh ZIPs extracted to folders with spaces and started from an unrelated working directory.
  Tests verified explicit profile overrides, independent portable storage, first-launch setup,
  absence of auto-started UT workers before configuration, and unchanged packaged resource hashes.
- Main tracker built/exported with Godot 4.6.2; native apps compiled with the Windows Framework64 compiler.

## Read-only live tests

Used the room and two slots explicitly supplied by the user. Room address, slot names, seed,
passwords, checked-location dumps, settings and screenshots from that live run are excluded from
source/release ZIPs.

- Spicy authenticated, loaded installed UT/APWorld logic and received a verified native board.
  Rendered all 46 tiles; the test stopped its runtime afterward.
- TTYD authenticated, loaded the game datapackage, confirmed its empty item history, and synced
  all 57 eligible cooking checks. Displayed the AP inventory estimate correctly.
- Main dashboard loaded both slots, their total/completed check counts and two independently
  verified UT workers. The test closed the dashboard and stopped its workers.
- All three final release ZIPs were extracted again and passed the opt-in live verification script.

## Limits

A matching running Dolphin game was not available, so exact in-game ingredient stock is not
claimed as live-tested. Its selection/freshness/identity rules passed offline tests; the live app
used its explicitly labeled AP estimate. Other games and different Archipelago/APWorld versions
have not been exhaustively tested. GitHub Actions has not run on GitHub yet; the same build and
verification scripts ran locally. The pinned Godot download helper has been syntax-reviewed,
with URLs/hashes checked against the official release; this session used the existing local
Godot installation rather than downloading the 1.17 GB template bundle again.

## Reproduce

```powershell
py -3 scripts/verify.py
# Optional; only use a room you are authorized to connect to:
py -3 scripts/live_verify.py --server "host:port" --spicy-slot "your-spicy-slot" --ttyd-slot "your-ttyd-slot"
```

Live evidence is written under ignored build/live-verify-* profiles. CI runs offline checks only.
