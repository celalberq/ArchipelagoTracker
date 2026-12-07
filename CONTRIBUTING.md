# Contributing

Keep changes scoped to one app or the shared layer. Use readable blocks and explicit names.
Build the affected app and run scripts/verify.py before submitting a change. Networking tests
must use an explicitly supplied room and disposable profile, and must not send LocationChecks,
chat commands, hints, or item grants. Never commit personal saves, room addresses, slot names,
passwords, APWorlds or downloaded toolchains.

A change to shared/runtime must be tested through the main tracker. Spicy64Tracker keeps its own
copy of these files in its own repository. Preserve the
legacy frontend behavior unless a UI change is specifically intended. Add regression tests for
protocol ordering, empty inventories, stale snapshots and migration changes.

See docs/LICENSING.md before public redistribution. Contributions must not remove upstream terms.

## Source style

Use four spaces for C#, Python and PowerShell, tabs for GDScript, and readable multiline
expressions around 100 columns. Keep explanations in docs rather than code comments;
required copyright/license notices must be preserved in the distribution.

Optional formatters used for this review: clang-format with .clang-format, Black 26.10.1
with a 100-column limit, gdtoolkit 4.5.0, and PSScriptAnalyzer's Invoke-Formatter.
These tools are not bundled and are not needed to run or build the apps. Python build and
test scripts use the standard library. Keep formatter downloads under ignored .tools/.
