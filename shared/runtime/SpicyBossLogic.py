import ast
import inspect
from importlib import import_module
from itertools import combinations


def bomb_count_rule(stage_name, required_hits, HasUnlock, And, Or):
    bombs = []
    bomb_slots = 5 if stage_name == "Bowser in the Sky" else 4
    for number in range(1, bomb_slots + 1):
        stage_item = f"{stage_name} - Bowser Arena Bomb {number}"
        rule = HasUnlock(stage_item, stage_item)
        if number < 5:
            global_item = f"Bowser Arena Bomb {number}"
            rule = rule | HasUnlock(global_item, global_item)
        bombs.append(rule)
    return Or(*(And(*group) for group in combinations(bombs, required_hits)))


def corrected_set_rules(source, namespace, filename):
    tree = ast.parse(source)
    function = next(
        node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name == "set_rules"
    )
    helpers = [
        node
        for node in ast.walk(function)
        if isinstance(node, ast.FunctionDef) and node.name == "bowser_arena_bomb_rule"
    ]
    if len(helpers) != 1:
        raise RuntimeError("Spicy64 Bowser bomb rule changed; compatibility fix needs review")
    helpers[0].body = ast.parse(
        "return _counter_bomb_count_rule(stage_name, required_hits, HasUnlock, And, Or)"
    ).body
    module = ast.fix_missing_locations(ast.Module(body=[function], type_ignores=[]))
    scope = dict(namespace, _counter_bomb_count_rule=bomb_count_rule)
    exec(compile(module, filename, "exec"), scope)
    return scope["set_rules"]


def install(world_type):
    package = import_module(world_type.__module__)
    rules = import_module(world_type.__module__ + ".Rules")
    if getattr(rules.set_rules, "_counter_bomb_count_fix", False):
        return
    original = rules.set_rules
    replacement = corrected_set_rules(inspect.getsource(rules), vars(rules), rules.__file__)
    replacement._counter_bomb_count_fix = True
    rules.set_rules = replacement

    if getattr(package, "set_rules", None) is original:
        package.set_rules = replacement
