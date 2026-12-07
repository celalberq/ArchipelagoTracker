import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent
DATA = ROOT.parent / "data/spicy"
if not DATA.is_dir():
    DATA = ROOT.parents[1] / "data/spicy"
CATALOG = json.loads((DATA / "catalog.json").read_text(encoding="utf-8"))
ROOMS = json.loads((DATA / "room-map.json").read_text(encoding="utf-8"))


def project(data, slot_data, stored, slot):
    options = slot_data.get("Options", {})
    streams = [
        "SM64SpicyFoundEntrances",
        "SM64SpicyFoundSubAreaEntrancesLow",
        "SM64SpicyFoundSubAreaEntrancesHigh",
    ]
    destinations = {d["id"] for d in CATALOG["destinations"]}
    entries = {}
    for row in CATALOG["rows"]:
        category = row["category"]
        option = {
            "Main courses": "main_course_shuffle",
            "Secret stages": "secret_course_shuffle",
            "Castle returns": "castle_return_shuffle",
        }.get(category, "sub_area_shuffle")
        mode = options.get(
            option,
            slot_data.get(
                {
                    "sub_area_shuffle": "SubAreaShuffleMode",
                    "castle_return_shuffle": "CastleReturnShuffleMode",
                }.get(option)
            ),
        )
        if category == "Castle returns" and mode == 2:
            entries[row["id"]] = {"dest": "", "type": "dynamic"}
            continue
        if mode == 0:
            entries[row["id"]] = {"dest": row["vanilla"], "type": "fixed"}
            continue
        value = stored.get(streams[row["stream"]] + "_" + str(slot))
        if value is None or not (int(value) & (1 << row["bit"])):
            continue
        raw = slot_data.get("AreaConnections", {}).get(row["mapKey"])
        if raw is None and row["stream"] == 0:
            raw = slot_data.get("AreaRando", {}).get(row["mapKey"])
        target = CATALOG["normal"].get(str(raw)) if str(raw).isdigit() else raw
        if target in destinations:
            entries[row["id"]] = {"dest": target, "type": "found"}

    checks = set()
    for name, region in data.get("location_regions", {}).items():
        coins = data.get("location_coin_sources", {}).get(name)
        if coins:
            totals = {}
            for physical, amount in coins["regions"].items():
                room = ROOMS["regions"].get(physical)
                totals[room] = totals.get(room, 0) + amount
            checks.update(
                room for room, amount in totals.items() if room and amount >= coins["required"]
            )
        elif region in ROOMS["regions"]:
            checks.add(ROOMS["regions"][region])
    available = set(data.get("entrances", [])) if data.get("entrance_status") == "ok" else set()
    alerts = [
        r["id"]
        for r in CATALOG["rows"]
        if entries.get(r["id"], {}).get("type") != "found"
        and (
            any(n.endswith(" -> " + r["id"][7:]) for n in available)
            if r["id"].startswith("normal:")
            else r["name"] in available
        )
    ]
    return dict(entries=entries, check_rooms=sorted(checks), available_zones=alerts)
