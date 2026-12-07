import sys
import unittest
from pathlib import Path
from types import SimpleNamespace as NS
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "shared/runtime"))
from UniversalTrackerBridge import snapshot


class BridgeTests(unittest.TestCase):
    def setUp(self):

        modules = {
            "types.RuleBuilder": NS(),
            "types.CoinChecks": NS(),
            "types.Locations": NS(parse_coin_count_check_location_name=lambda name: None),
        }
        import importlib

        original = importlib.import_module
        mocked = patch(
            "importlib.import_module",
            side_effect=lambda name: modules[name] if name in modules else original(name),
        )
        mocked.start()
        self.addCleanup(mocked.stop)

    def fixture(self):
        world = NS(
            game="Future game",
            player=1,
            ut_can_gen_without_yaml=True,
            location_name_to_id={"Reachable": 1, "Checked": 2, "Locked": 3, "Event": None},
            get_locations=lambda: [
                NS(address=i, name=name, parent_region=NS(name="Test room"))
                for i, name in [(1, "Reachable"), (2, "Checked"), (3, "Locked"), (None, "Event")]
            ],
            get_data_package_data=lambda: {"checksum": "match"},
            multiworld=NS(has_beaten_game=lambda state, player: False),
        )
        ctx = NS(
            tracker_core=NS(get_current_world=lambda: world, gen_error=""),
            missing_locations={1, 3},
            checksums={"Future game": "match"},
            waiting_on_entrances=False,
            items_received=[1],
            seed_name="seed",
            auth="slot",
        )
        result = NS(
            state=object(),
            in_logic_locations=["Reachable", "Checked", "Reachable", "Event"],
            prog_items={"Key": 1},
        )
        return ctx, result, world

    def test_only_unique_missing_server_locations(self):
        ctx, result, _ = self.fixture()
        data = snapshot(ctx, result)
        self.assertEqual(data["locations"], ["Reachable"])
        self.assertEqual(data["status"], "ok")
        self.assertNotIn("checked_count", data)

    def test_go_mode_and_zero_reachable_bk(self):
        ctx, result, world = self.fixture()
        data = snapshot(ctx, result)
        self.assertEqual(data["goal_summary"], "Not go mode")
        self.assertFalse(data["goal_reachable"])
        self.assertEqual(data["bk_reason"], "")
        result.in_logic_locations = ["Checked"]
        world.multiworld.has_beaten_game = lambda state, player: True
        data = snapshot(ctx, result)
        self.assertEqual(data["goal_summary"], "Go mode")
        self.assertTrue(data["goal_reachable"])
        self.assertEqual(data["count"], 0)
        self.assertTrue(data["bk_reason"])

    def test_ttyd_shops_do_not_block_bk_but_remain_available(self):
        ctx, result, world = self.fixture()
        world.game = "Paper Mario: The Thousand-Year Door"
        ctx.checksums[world.game] = "match"
        with patch(
            "importlib.import_module",
            return_value=NS(get_locations_by_tags=lambda tag: [NS(name="Reachable")]),
        ):
            data = snapshot(ctx, result)
            self.assertEqual(data["count"], 1)
            self.assertEqual(data["locations"], ["Reachable"])
            self.assertEqual(data["bk_shop_locations"], ["Reachable"])
            self.assertIn("Only TTYD shop", data["bk_reason"])
            result.in_logic_locations.append("Locked")
            data = snapshot(ctx, result)
            self.assertEqual(data["count"], 2)
            self.assertEqual(data["bk_reason"], "")

    def test_ttyd_missing_metadata_does_not_invent_shops(self):
        ctx, result, world = self.fixture()
        world.game = "Paper Mario: The Thousand-Year Door"
        ctx.checksums[world.game] = "match"
        with patch("importlib.import_module", side_effect=ImportError):
            data = snapshot(ctx, result)
            self.assertEqual(data["bk_reason"], "")
            self.assertEqual(data["count"], 1)

    def test_missing_model_is_unverified(self):
        ctx, result, _ = self.fixture()
        ctx.missing_locations.add(99)
        self.assertEqual(snapshot(ctx, result)["unknown_location_ids"], [99])
        self.assertEqual(snapshot(ctx, result)["status"], "unverified")

    def test_mismatched_package(self):
        ctx, result, _ = self.fixture()
        ctx.checksums["Future game"] = "old"
        self.assertEqual(snapshot(ctx, result)["status"], "unverified")

    def test_yaml_never_claimed_verified(self):
        ctx, result, world = self.fixture()
        world.ut_can_gen_without_yaml = False
        self.assertEqual(snapshot(ctx, result)["status"], "unverified")

    def test_failed_generation_has_no_count(self):
        ctx, result, _ = self.fixture()
        result.state = None
        self.assertNotIn("count", snapshot(ctx, result))
        self.assertEqual(snapshot(ctx, result)["status"], "error")

    def test_waiting_entrance_data(self):
        ctx, result, _ = self.fixture()
        ctx.waiting_on_entrances = True
        self.assertEqual(snapshot(ctx, result)["status"], "unverified")

    def test_spicy_entrances_are_separate_from_check_count(self):
        ctx, result, world = self.fixture()
        world.game = "SM64: Spicy Mycena 64"
        ctx.checksums[world.game] = "match"
        result.unconnected_entrances = [
            NS(name="PSS entrance", connected_region=None),
            NS(name="PSS entrance", connected_region=None),
            NS(name="Already discovered", connected_region=object()),
        ]
        data = snapshot(ctx, result)
        self.assertEqual(data["entrances"], ["PSS entrance"])
        self.assertEqual(data["entrance_count"], 1)
        self.assertEqual(data["count"], 1)
        result.unconnected_entrances = []
        self.assertEqual(snapshot(ctx, result)["entrances"], [])

    def test_entrances_wait_for_discovery_sync(self):
        ctx, result, world = self.fixture()
        world.game = "SM64: Spicy Mycena 64"
        ctx.waiting_on_entrances = True
        result.unconnected_entrances = [NS(name="PSS entrance", connected_region=None)]
        data = snapshot(ctx, result)
        self.assertEqual(data["entrance_status"], "waiting")
        self.assertNotIn("entrances", data)

    def test_spicy_bk_requires_no_checks_and_no_unexplored_zones(self):
        ctx, result, world = self.fixture()
        world.game = "SM64: Spicy Mycena 64"
        ctx.checksums[world.game] = "match"
        result.in_logic_locations = []
        result.unconnected_entrances = [NS(name="New loading zone", connected_region=None)]
        data = snapshot(ctx, result)
        self.assertEqual(data["count"], 0)
        self.assertEqual(data["entrance_count"], 1)
        self.assertEqual(data["bk_reason"], "")

        result.unconnected_entrances[0].connected_region = object()
        self.assertTrue(snapshot(ctx, result)["bk_reason"])
        result.in_logic_locations = ["Reachable"]
        self.assertEqual(snapshot(ctx, result)["bk_reason"], "")

    def test_spicy_unknown_discovery_data_does_not_claim_bk(self):
        ctx, result, world = self.fixture()
        world.game = "SM64: Spicy Mycena 64"
        result.in_logic_locations = []
        self.assertEqual(snapshot(ctx, result)["bk_reason"], "")
        result.unconnected_entrances = []
        ctx.waiting_on_entrances = True
        self.assertEqual(snapshot(ctx, result)["bk_reason"], "")

    def test_missing_entrance_api_is_not_zero(self):
        ctx, result, world = self.fixture()
        world.game = "SM64: Spicy Mycena 64"
        data = snapshot(ctx, result)
        self.assertEqual(data["entrance_status"], "unsupported")
        self.assertNotIn("entrance_count", data)


if __name__ == "__main__":
    unittest.main()
