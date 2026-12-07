> **Note:** this was written when ArchipelagoTracker was part of the combined Archipelago Tracker Suite, so parts of it also mention the other trackers. They now live in their own repositories: [ArchipelagoTracker](https://github.com/celalberq/ArchipelagoTracker), [Spicy64Tracker](https://github.com/celalberq/Spicy64Tracker) and [TTYDCooking](https://github.com/celalberq/TTYDCooking).

# Migration

Keep the original app folders as backups. The suite uses new profile names and never changes them.

- Spicy: connect the new app to the intended room, then use Import on an old Backup export.
  Live discoveries remain authoritative; imported notes and manual overrides are merged.
- TTYD: export progress from the old app and import it in the new app. Manual progress and live
  completion stay separate. Connection passwords are not imported or shipped.
- Main: for a fresh start, use Settings and import the room players. For manual migration, close
  the new app and copy your existing APSettings.json, RoomYAMLs/ and room_logs/ into the new
  archipelago profile. Keep your old folder untouched. Review YAML folder references in Settings;
  saved dependency paths are rediscovered if no longer present.

Normal profiles: %APPDATA%/ArchipelagoTrackerSuite/<app>.
Independent portable profiles: <extracted folder>/user-data/<app> when portable.flag exists.
A new download uses the same normal profile; a portable copy is intentionally independent.
