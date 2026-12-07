import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "shared/runtime"))
from SpicyBossLogic import bomb_count_rule, corrected_set_rules
from NativeSpicySnapshot import project


class Rule:
    def __init__(self, evaluate):
        self.evaluate = evaluate

    def __or__(self, other):
        return Or(self, other)


def HasUnlock(global_name, stage_name):
    return Rule(lambda items: stage_name in items)


def And(*rules):
    return Rule(lambda items: all(rule.evaluate(items) for rule in rules))


def Or(*rules):
    return Rule(lambda items: any(rule.evaluate(items) for rule in rules))


class BossLogicTests(unittest.TestCase):
    def rule(self, health):
        return bomb_count_rule("Stage", health, HasUnlock, And, Or)

    def items(self, *numbers):
        return {f"Stage - Bowser Arena Bomb {number}" for number in numbers}

    def test_dark_world_any_one_bomb(self):
        self.assertTrue(self.rule(1).evaluate(self.items(2, 3)))

    def test_fire_sea_any_two_bombs(self):
        self.assertTrue(self.rule(2).evaluate(self.items(1, 3, 4)))
        self.assertTrue(self.rule(2).evaluate(self.items(3, 4)))
        self.assertFalse(self.rule(2).evaluate(self.items(3)))

    def test_sky_three_bombs_and_fifth_bomb(self):
        rule = bomb_count_rule("Bowser in the Sky", 3, HasUnlock, And, Or)
        items = {f"Bowser in the Sky - Bowser Arena Bomb {n}" for n in (2, 4, 5)}
        self.assertTrue(rule.evaluate(items))
        self.assertFalse(rule.evaluate(items - {"Bowser in the Sky - Bowser Arena Bomb 5"}))
        self.assertFalse(self.rule(1).evaluate(self.items(5)))

    def test_global_and_stage_same_number_count_once(self):
        self.assertFalse(self.rule(2).evaluate(self.items(3) | {"Bowser Arena Bomb 3"}))
        self.assertTrue(self.rule(2).evaluate(self.items(3) | {"Bowser Arena Bomb 1"}))

    def test_replacement_preserves_bowser_requirement(self):
        source = """
def set_rules(stage_name, health):
    def bowser_arena_bomb_rule(stage_name, required_hits):
        raise AssertionError('old rule was used')
    return HasUnlock('Bowser', 'Bowser'), bowser_arena_bomb_rule(stage_name, health)
"""
        patched = corrected_set_rules(source, globals(), "<test>")
        bowser, bombs = patched("Stage", 2)
        rule = And(bowser, bombs)
        self.assertFalse(rule.evaluate(self.items(1, 3)))
        self.assertTrue(rule.evaluate(self.items(1, 3) | {"Bowser"}))

    def test_only_unchecked_rewards_color_board(self):
        data = {
            "location_regions": {
                "Bowser in the Fire Sea - Key": "Bowser in the Fire Sea - Bowser Arena"
            }
        }
        self.assertIn("bowser_2", project(data, {}, {}, 1)["check_rooms"])
        data["location_regions"] = {}
        self.assertNotIn("bowser_2", project(data, {}, {}, 1)["check_rooms"])


if __name__ == "__main__":
    unittest.main()
