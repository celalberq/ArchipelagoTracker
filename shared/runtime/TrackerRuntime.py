import sys
import os
import json
import logging
import tempfile
import time
import asyncio
import re
from pathlib import Path

sys.dont_write_bytecode = True
root = Path(os.environ["COUNTER_ROOT"])
data_root = Path(os.environ.get("COUNTER_DATA_ROOT", str(root)))
session = os.environ["COUNTER_SESSION"]
native_connection = (
    json.loads(os.environ["COUNTER_NATIVE_CONNECTION"])
    if session == "spicy-board-native" and os.environ.get("COUNTER_NATIVE_CONNECTION")
    else None
)
slot_name = native_connection["slot"] if native_connection else os.environ["COUNTER_SLOT"]
status_dir = data_root / "tracker_status" / session
status_dir.mkdir(parents=True, exist_ok=True)
destination = status_dir / (re.sub(r'[<>:"/\\|?*]', "_", slot_name) + ".json")

if native_connection:
    destination = status_dir / "native-board.json"


def publish(data):
    data = dict(data, session=session, updated=time.time())
    temporary = destination.with_suffix(".tmp")
    temporary.write_text(json.dumps(data), encoding="utf-8")
    for attempt in range(5):
        try:
            os.replace(temporary, destination)
            return
        except PermissionError:
            time.sleep(0.02)


publish({"status": "starting", "message": "Loading installed Universal Tracker/APWorlds…"})
try:
    config = json.loads((data_root / "APSettings.json").read_text(encoding="utf-8-sig"))
    if native_connection:
        config["archipelago_connection_data"] = dict(
            url=native_connection["url"], password=native_connection.get("password", "")
        )
    install = Path(os.environ["COUNTER_AP_EXE"]).parent
    tempfile.tempdir = str(status_dir / ("temp-" + destination.stem))
    Path(tempfile.tempdir).mkdir(exist_ok=True)
    sys.frozen = True
    sys.executable = os.environ["COUNTER_AP_EXE"]
    sys.argv = [sys.executable, "--nogui"]
    import importlib.abc
    import importlib.util
    import importlib.machinery

    class FrozenExtensions(importlib.abc.MetaPathFinder):
        def find_spec(self, fullname, path=None, target=None):
            for suffix in importlib.machinery.EXTENSION_SUFFIXES:
                file = install / "lib" / (fullname + suffix)
                if file.is_file():
                    return importlib.util.spec_from_file_location(
                        fullname,
                        str(file),
                        loader=importlib.machinery.ExtensionFileLoader(fullname, str(file)),
                    )

    sys.meta_path.insert(0, FrozenExtensions())
    import Utils

    Utils.cache_path.cached_path = str(status_dir / ("cache-" + destination.stem))
    Path(Utils.cache_path()).mkdir(exist_ok=True)
    logging.basicConfig(
        level=logging.INFO,
        handlers=[logging.FileHandler(destination.with_suffix(".log"), encoding="utf-8")],
        force=True,
    )
    from worlds.tracker.TrackerClient import TrackerGameContext
    from CommonClient import server_loop
    from worlds.AutoWorld import AutoWorldRegister

    sys.path.insert(0, str(root / "runtime"))
    from UniversalTrackerBridge import snapshot

    spicy_world = AutoWorldRegister.world_types.get("SM64: Spicy Mycena 64")
    if spicy_world is not None:
        from SpicyBossLogic import install as install_boss_logic

        install_boss_logic(spicy_world)

    class LiveTracker(TrackerGameContext):
        problem = None
        board_slot_data = None

        def load_seed_data(self):

            pass

        def persist_seed_data(self):
            pass

        def updateTracker(self):
            try:
                result = super().updateTracker()
                if self.slot is not None:
                    data = self.problem or snapshot(self, result)
                    if self.board_slot_data is not None and not self.problem:
                        from NativeSpicySnapshot import project

                        data["native_board"] = project(
                            data, self.board_slot_data, self.stored_data, self.slot
                        )
                        data["board_identity"] = [
                            config["archipelago_connection_data"]["url"],
                            self.seed_name,
                            self.team,
                            self.slot,
                        ]
                    publish(data)
                return result
            except Exception as exc:
                self.problem = {"status": "error", "message": "UT calculation failed: " + str(exc)}
                publish(self.problem)
                logging.exception("UT calculation failed")
                return None

        def on_package(self, cmd, args):
            if cmd == "Connected":
                self.problem = None
                game = args["slot_info"][str(args["slot"])][1]
                if native_connection and game != "SM64: Spicy Mycena 64":
                    self.problem = {
                        "status": "unsupported",
                        "message": "This slot is for " + game + ". Choose a Spicy64 slot.",
                    }
                    publish(self.problem)
                    return
                self.board_slot_data = (
                    args.get("slot_data") if game == "SM64: Spicy Mycena 64" else None
                )
                cls = AutoWorldRegister.world_types.get(game)
                if cls is None or getattr(cls, "disable_ut", False):
                    self.problem = {
                        "status": "unsupported",
                        "message": "APWorld is not installed or its author disables UT: " + game,
                    }
                    publish(self.problem)
                    return
                if not getattr(cls, "ut_can_gen_without_yaml", False):
                    folder = Path(self.tracker_core.player_folder_override)
                    if not list(folder.glob("*.yaml")) and not list(folder.glob("*.yml")):
                        self.problem = {
                            "status": "unverified",
                            "message": "This installed APWorld needs the original seed YAML for "
                            + slot_name
                            + ". Place it in the configured YAML directory and restart. Reachability unavailable.",
                        }
                        publish(self.problem)
                        return
                    self.run_generator()
            elif cmd == "ConnectionRefused":
                self.problem = {
                    "status": "error",
                    "message": "Connection refused: " + str(args.get("errors", [])),
                }
                publish(self.problem)
            try:
                super().on_package(cmd, args)
            except Exception as exc:
                self.problem = {
                    "status": "error",
                    "message": "UT connection/reconstruction failed: " + str(exc),
                }
                publish(self.problem)
                logging.exception("UT package failed")

    async def run_live():
        ctx = LiveTracker(
            config["archipelago_connection_data"]["url"],
            config["archipelago_connection_data"].get("password"),
        )
        ctx.auth = slot_name
        import shutil
        import yaml

        folder = status_dir / ("yaml-" + destination.stem)
        folder.mkdir(exist_ok=True)
        yaml_directory = config.get("tracker_yaml_directory", "").strip()
        source = Path(yaml_directory) if yaml_directory else install / "Players"
        if not source.is_absolute():
            source = data_root / source
        for path in (
            list(source.glob("*.yaml"))
            + list(source.glob("*.yml"))
            + list((install / "Players").glob("*.yaml"))
            + list((install / "Players").glob("*.yml"))
        ):
            profile = yaml.safe_load(path.read_text(encoding="utf-8-sig"))
            if isinstance(profile, dict) and profile.get("name") == slot_name:
                shutil.copyfile(path, folder / path.name)
                break
        ctx.tracker_core.player_folder_override = str(folder)
        ctx.server_task = asyncio.create_task(server_loop(ctx))
        interval = max(
            0.5, min(60, float(config.get("universal_tracker", {}).get("refresh_interval", 2)))
        )
        try:
            while not ctx.exit_event.is_set():
                ctx.tracker_core.player_folder_override = str(folder)
                if ctx.problem:
                    publish(ctx.problem)
                elif (
                    ctx.server is not None and ctx.slot is not None and not ctx.server.socket.closed
                ):
                    ctx.updateTracker()
                else:
                    publish(
                        {
                            "status": "disconnected",
                            "message": "Disconnected — connecting/reconnecting to room…",
                        }
                    )
                await asyncio.sleep(interval)
        finally:
            await ctx.shutdown()

    asyncio.run(run_live())
except Exception as exc:
    logging.exception("Universal Tracker bridge failed")
    publish({"status": "error", "message": "Bridge failed: " + str(exc)})
    raise
