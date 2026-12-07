# Credits and third-party notices

This is a personal, non-commercial hobby project made for fun and for tracking Archipelago
playthroughs. It is not an official Archipelago or Nintendo product. Original authors retain
their rights. Credits do not imply endorsement.

| Project / authors | Used for | Terms and notices |
|---|---|---|
| [ArchipelagoCounter — SimplyBLG](https://github.com/SimplyBLGDev/ArchipelagoCounter) | Original main tracker and Godot frontend | Custom non-commercial use/modification terms; retained verbatim in LICENSE.txt. |
| [Godot Engine contributors](https://godotengine.org/) | Main app engine and exported runtime | MIT. Copyright 2014-present Godot Engine contributors; 2007-2014 Juan Linietsky, Ariel Manzur. [Engine license and third-party notices](https://godotengine.org/license/) (accepted attribution link). |
| [Archipelago contributors](https://github.com/ArchipelagoMW/Archipelago) | Room protocol and externally installed runtime | MIT; docs/licenses/ArchipelagoMW_Archipelago-LICENSE.txt. |
| [Universal Tracker — FarisTheAncient and contributors](https://github.com/FarisTheAncient/Archipelago/tree/tracker) | Externally installed reachability engine | MIT; docs/licenses/FarisTheAncient_Archipelago-LICENSE.txt. |
| [Spicy Mycena 64 APWorld — Alchav and contributors](https://github.com/Alchav/Archipelago) | Spicy entrance/catalog facts and installed world logic | Repository MIT terms; docs/licenses/Alchav_Archipelago-LICENSE.txt. |
| [ArchipelagoTTYD — jamesbrq](https://github.com/jamesbrq/ArchipelagoTTYD) | Cooking check definitions, ingredient flags and AP integration reference | MIT; docs/licenses/jamesbrq_ArchipelagoTTYD-LICENSE.txt. Copyright 2025 jamesbrq. |
| [dolphin-memory-engine — aldelaro5 and contributors](https://github.com/aldelaro5/dolphin-memory-engine) | Optional read-only memory reader supplied by the user's TTYD APWorld | MIT; docs/licenses/dolphin-memory-engine-LICENSE.txt. Copyright 2017 aldelaro5. Its notice is also preserved when extracted into the profile. |
| [TTYDAP — jamesbrq and contributors](https://github.com/jamesbrq/TTYDAP) | Reference for cooking behavior and kitchen flags | GPL-3.0 upstream mod; no mod source or binary is bundled. [License](https://github.com/jamesbrq/TTYDAP/blob/main/LICENSE). |
| [Super Mario Wiki contributors](https://www.mariowiki.com/List_of_recipes_in_Paper_Mario:_The_Thousand-Year_Door) | Recipe-table reference adapted into data/ttyd/recipes.json; Space Food reference and regional notes | Wiki-derived material is credited separately below; it is not covered by the tracker code license. |

## Recipe reference material

Sources: [TTYD recipe table](https://www.mariowiki.com/List_of_recipes_in_Paper_Mario:_The_Thousand-Year_Door)
and [Space Food](https://www.mariowiki.com/Space_Food), by Super Mario Wiki contributors.
Changes: table converted to JSON, combinations grouped by dish/version, search aliases and
tracker status fields added, reference notes summarized for this UI.

The wiki's [copyright policy](https://www.mariowiki.com/MarioWiki:Copyrights) licenses current
text under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/), with earlier text
under CC BY-SA 3.0 and sometimes GFDL. The adapted wiki material in recipes.json and
reference.txt is provided under CC BY-SA 4.0, preserving source attribution and indicating
changes. This does not relicense the application's code or any game artwork. The original
snapshot's complete revision history has not been reconstructed; keep these source links
and review the source revisions before public redistribution.

## Supplied projects and assets

The supplied Archipelago_Desktop_Converted project inspired the separate-app/shared-core
organization. Its Tkinter implementation is not included. The C# Spicy/TTYD frontends were
carried forward from the supplied local trackers and updated for this suite.

The retained app icons came from the supplied projects; their separate artwork provenance
has not been established. Game names and artwork remain with their respective owners.
See docs/LICENSING.md for the remaining public-release questions.

Archipelago/UT/APWorld archives, Python, Dolphin, game executables and ROMs are not bundled.
The optional reader is extracted from the user's installed APWorld, not downloaded by us.
