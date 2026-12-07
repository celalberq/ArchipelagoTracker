import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "shared/runtime"))
from NativeSpicySnapshot import project, CATALOG


class NativeBoardTests(unittest.TestCase):
    def fixture(self):
        return (
            {
                "entrance_status": "ok",
                "entrances": [
                    "Castle First Floor -> Bob-omb Battlefield",
                    "Cool, Cool Mountain - Chimney",
                ],
                "location_regions": {},
            },
            {
                "Options": {
                    "main_course_shuffle": 1,
                    "secret_course_shuffle": 1,
                    "sub_area_shuffle": 1,
                },
                "AreaConnections": {"91": "ccm_slide"},
            },
            {},
        )

    def test_hidden_mapping_not_published(self):
        data, slot, stored = self.fixture()
        result = project(data, slot, stored, 1)
        self.assertEqual(result["entries"], {})
        self.assertIn("normal:Bob-omb Battlefield", result["available_zones"])
        self.assertIn("ccm_slide", result["available_zones"])

    def test_discovered_mapping_and_alert_removal(self):
        data, slot, stored = self.fixture()
        stored["SM64SpicyFoundEntrances_1"] = 1
        result = project(data, slot, stored, 1)
        self.assertEqual(
            result["entries"]["normal:Bob-omb Battlefield"], {"dest": "ccm_slide", "type": "found"}
        )
        self.assertNotIn("normal:Bob-omb Battlefield", result["available_zones"])

    def test_numeric_destination(self):
        data, slot, stored = self.fixture()
        slot["AreaConnections"]["91"] = 91
        stored["SM64SpicyFoundEntrances_1"] = 1
        self.assertEqual(
            project(data, slot, stored, 1)["entries"]["normal:Bob-omb Battlefield"]["dest"],
            CATALOG["normal"]["91"],
        )

    def test_fixed_and_wrong_slot(self):
        data, slot, stored = self.fixture()
        stored["SM64SpicyFoundEntrances_2"] = 1
        self.assertEqual(project(data, slot, stored, 1)["entries"], {})
        slot["Options"]["main_course_shuffle"] = 0
        self.assertEqual(
            project(data, slot, stored, 1)["entries"]["normal:Bob-omb Battlefield"]["type"], "fixed"
        )

    def test_waiting_and_physical_coin_ownership(self):
        data, slot, stored = self.fixture()
        data["entrance_status"] = "waiting"
        data["location_regions"] = {
            "Coins": "Cool, Cool Mountain",
            "Star": "Jolly Roger Bay - Sunken Ship",
        }
        data["location_coin_sources"] = {
            "Coins": {
                "required": 100,
                "regions": {"Cool, Cool Mountain": 70, "Cool, Cool Mountain - Secret Slide": 40},
            }
        }
        result = project(data, slot, stored, 1)
        self.assertEqual(result["available_zones"], [])
        self.assertEqual(result["check_rooms"], ["jrb_ship"])

    def test_high_stream_bits(self):
        data, slot, stored = self.fixture()
        row = next(r for r in CATALOG["rows"] if r["stream"] == 2)
        stored["SM64SpicyFoundSubAreaEntrancesHigh_1"] = 1 << row["bit"]
        slot["AreaConnections"][row["mapKey"]] = "sl_igloo"
        self.assertEqual(project(data, slot, stored, 1)["entries"][row["id"]]["dest"], "sl_igloo")

    def test_downtown_checks_color_wdw_destinations(self):
        from NativeSpicySnapshot import ROOMS

        data, slot, stored = self.fixture()
        names = [
            "Chapel Alcove Red Coin",
            "Gray Building Red Coin",
            "Gray Building with Orange Roof Red Coin",
            "Statue Wall Red Coin 1",
            "Statue Wall Red Coin 2",
        ]
        data["location_regions"] = {
            "Wet-Dry World - " + name: "Wet-Dry World - Downtown" for name in names
        }
        result = project(data, slot, stored, 1)
        for level in ("Low", "Middle", "High"):
            self.assertIn(ROOMS["destinations"]["Wet-Dry World " + level], result["check_rooms"])
        self.assertNotIn(ROOMS["destinations"]["sl_igloo"], result["check_rooms"])
        data["location_regions"] = {}
        self.assertEqual(project(data, slot, stored, 1)["check_rooms"], [])


if __name__ == "__main__":
    unittest.main()
