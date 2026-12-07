import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "shared/runtime"))
import NativeKitchen


class DependencyPathTests(unittest.TestCase):
    def test_reader_cache_preserves_license_without_copying_other_files(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            world = base / "ttyd.apworld"
            with zipfile.ZipFile(world, "w") as archive:
                archive.writestr("ttyd/Data.py", "INGREDIENT_UNLOCK_FLAGS = {1: 42}")
                archive.writestr("ttyd/json/items.json", '[{"rom_id":1,"item_name":"Mushroom"}]')
                archive.writestr("ttyd/lib/dolphin_memory_engine_ttyd/__init__.py", "")
                archive.writestr("ttyd/lib/dolphin_memory_engine_ttyd/LICENSE", "MIT test notice")
                archive.writestr("ttyd/lib/dolphin_memory_engine_ttyd/unrelated.exe", "excluded")
            reader = NativeKitchen.Reader.__new__(NativeKitchen.Reader)
            reader.flags = {"Mushroom": 42}
            with patch.object(NativeKitchen, "apworld_path", return_value=world), patch.object(
                NativeKitchen, "USER_ROOT", base
            ), patch.object(NativeKitchen.importlib, "import_module"), patch.object(
                os, "add_dll_directory", create=True
            ), patch.object(
                sys, "path", list(sys.path)
            ):
                reader.load()
            notices = list((base / ".runtime").rglob("LICENSE"))
            self.assertEqual(len(notices), 1)
            self.assertEqual(notices[0].read_text(), "MIT test notice")
            self.assertFalse(list((base / ".runtime").rglob("*.exe")))

    def test_relative_ttyd_path_follows_moved_app(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            app = base / "download one"
            app.mkdir()
            world = app / "dependencies/ttyd.apworld"
            world.parent.mkdir()
            world.touch()
            profile = base / "profile"
            profile.mkdir()
            (profile / "runtime-settings.json").write_text(
                json.dumps({"apworld_path": "dependencies/ttyd.apworld"})
            )
            moved = base / "download two"
            app.rename(moved)
            with patch.dict(os.environ, {"TTYD_APWORLD": ""}), patch.object(
                NativeKitchen, "APP_ROOT", moved
            ), patch.object(NativeKitchen, "USER_ROOT", profile):
                self.assertEqual(NativeKitchen.apworld_path(), moved / "dependencies/ttyd.apworld")

    @unittest.skipUnless(os.name == "nt", "Windows dependency resolver")
    def test_stale_setting_falls_back_to_moved_portable_installation(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            app = base / "old app"
            install = app / "Archipelago"
            (install / "lib").mkdir(parents=True)
            (install / "lib/library.zip").touch()
            (install / "python313.dll").touch()
            (install / "ArchipelagoLauncher.exe").touch()
            stale = install / "ArchipelagoLauncher.exe"
            moved = base / "new app"
            app.rename(moved)
            env = dict(os.environ)
            env.pop("TRACKER_DEPENDENCY_REQUEST", None)
            result = subprocess.run(
                [
                    "powershell.exe",
                    "-NoProfile",
                    "-NonInteractive",
                    "-ExecutionPolicy",
                    "Bypass",
                    "-File",
                    str(ROOT / "shared/runtime/Resolve-Dependency.ps1"),
                    "-Kind",
                    "archipelago",
                    "-AppRoot",
                    str(moved),
                    "-Configured",
                    str(stale),
                ],
                cwd=base,
                env=env,
                capture_output=True,
                text=True,
                check=True,
                timeout=30,
                creationflags=subprocess.CREATE_NO_WINDOW,
            )
            self.assertEqual(
                Path(result.stdout.strip()), moved / "Archipelago/ArchipelagoLauncher.exe"
            )


if __name__ == "__main__":
    unittest.main()
