from pathlib import Path
import importlib.util
import json
import unittest

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("package_source", ROOT / "scripts/package_source.py")
package = importlib.util.module_from_spec(spec)
spec.loader.exec_module(package)


class DistributionTests(unittest.TestCase):
    def test_source_allowlist_excludes_local_state(self):
        files = package.source_files()
        self.assertTrue(files)
        private = {
            "APSettings.json",
            "native-state.json",
            "progress.json",
            "settings.json",
            "runtime-settings.json",
        }
        for path in files:
            relative = path.relative_to(ROOT)
            self.assertNotIn(relative.parts[0], {"build", "dist", ".tools"})
            self.assertNotIn(path.name, private)
            self.assertNotIn(path.suffix, {".exe", ".dll", ".pck", ".pyc", ".log"})

    def test_defaults_have_no_connection_or_progress(self):
        config = json.loads((ROOT / "apps/archipelago/src/APSettings.defaults.json").read_text())
        self.assertEqual(config["games"], [])
        self.assertEqual(config["archipelago_connection_data"]["password"], "")
        self.assertEqual(config["universal_tracker"]["executable_path"], "")
        self.assertEqual(config["tracker_yaml_directory"], "RoomYAMLs")

    def test_shared_runtime_is_included_by_builder(self):
        text = (ROOT / "scripts/build.py").read_text()
        for name in [
            "Resolve-Dependency.ps1",
            "TrackerRuntime.py",
            "NativeKitchen.py",
            "LogicBridge.ps1",
        ]:
            self.assertIn(name, text)
        self.assertTrue((ROOT / ".github/workflows/windows.yml").is_file())

    def test_catalogs_match_retained_frontends(self):
        recipes = json.loads((ROOT / "data/ttyd/recipes.json").read_text())
        catalog = json.loads((ROOT / "data/spicy/catalog.json").read_text())
        self.assertEqual(len(recipes), 86)
        self.assertEqual(len(catalog["displayOrder"]), 46)
        self.assertEqual(len(catalog["rows"]), 52)


if __name__ == "__main__":
    unittest.main()
