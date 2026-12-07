def counted_coin_regions(evaluation, course, defaults, methods):

    def visit(source):
        if not source.counted or not source.available or source.coins <= 0:
            return {}
        if source.children:
            totals = {}
            for child in source.children:
                for region, amount in visit(child).items():
                    totals[region] = totals.get(region, 0) + amount

            total = sum(totals.values())
            if total > source.coins:
                totals = {
                    region: amount * source.coins / total for region, amount in totals.items()
                }
            return totals
        region = methods.get(source.source_id, defaults.get(course))
        return {region: source.coins} if region else {}

    totals = {}
    for source in evaluation.children:
        for region, amount in visit(source).items():
            totals[region] = totals.get(region, 0) + amount
    return totals


def snapshot(ctx, result):
    world = ctx.tracker_core.get_current_world()
    if world is None or result is None or result.state is None:
        return {
            "status": "error",
            "message": ctx.tracker_core.gen_error
            or "UT could not reconstruct this slot. Check the installed APWorld and original seed YAML.",
        }
    modeled = {loc.address for loc in world.get_locations() if isinstance(loc.address, int)}
    missing = set(ctx.missing_locations)
    unknown = missing - modeled
    names = world.location_name_to_id
    reachable = sorted(
        {name for name in result.in_logic_locations if names.get(name) in missing}, key=str.casefold
    )
    entrance_data = {}
    location_regions = {
        loc.name: loc.parent_region.name for loc in world.get_locations() if loc.name in reachable
    }
    if world.game == "SM64: Spicy Mycena 64":
        from importlib import import_module

        package = type(world).__module__
        coin_rules = import_module(package + ".RuleBuilder")
        coin_checks = import_module(package + ".CoinChecks")
        locations = import_module(package + ".Locations")
        coin_locations = {}
        for name in reachable:
            parsed = locations.parse_coin_count_check_location_name(name)
            if parsed is None:
                continue
            course, required = parsed
            evaluation = coin_rules.evaluate_coins(result.state, world.player, course, required)
            if isinstance(evaluation, coin_rules.CoinEvaluation):
                coin_locations[name] = dict(
                    required=required,
                    regions=counted_coin_regions(
                        evaluation,
                        course,
                        coin_checks.COIN_SOURCE_DEFAULT_REGION_NAMES,
                        coin_checks.COIN_SOURCE_METHOD_REGION_NAMES,
                    ),
                )

        entrances = getattr(result, "unconnected_entrances", None)
        if ctx.waiting_on_entrances:
            entrance_data = dict(
                entrance_status="waiting", entrance_message="Waiting for entrance discovery data."
            )
        elif entrances is None:
            entrance_data = dict(
                entrance_status="unsupported",
                entrance_message="Installed UT does not expose available entrances.",
            )
        else:
            available_entrances = sorted(
                {entrance.name for entrance in entrances if entrance.connected_region is None},
                key=str.casefold,
            )
            entrance_data = dict(
                entrance_status="ok",
                entrances=available_entrances,
                entrance_count=len(available_entrances),
            )
        entrance_data["location_coin_sources"] = coin_locations
    remote = ctx.checksums.get(world.game)
    local = world.get_data_package_data().get("checksum")
    reasons = []
    if not getattr(world, "ut_can_gen_without_yaml", False):
        reasons.append(
            "YAML-based reconstruction: seed options and randomized topology are not independently verified."
        )
    if not remote or remote != local:
        reasons.append(
            "Local APWorld datapackage does not match the server; install the matching version."
        )
    if unknown:
        reasons.append(
            "%d unchecked server locations are absent from the reconstructed world." % len(unknown)
        )
    if ctx.waiting_on_entrances:
        reasons.append("Waiting for UT entrance data.")

    bk_shops = []
    if world.game == "Paper Mario: The Thousand-Year Door":
        from importlib import import_module

        try:
            ttyd_locations = import_module(type(world).__module__ + ".Locations")
            shop_names = {
                location.name for location in ttyd_locations.get_locations_by_tags("shop")
            }
            bk_shops = [name for name in reachable if name in shop_names]
        except (ImportError, AttributeError):

            pass
    bk_reason = (
        "No reachable unchecked locations."
        if not reachable
        else (
            "Only TTYD shop checks are reachable. They remain listed as available checks."
            if len(bk_shops) == len(reachable)
            else ""
        )
    )
    if world.game == "SM64: Spicy Mycena 64":

        if entrance_data.get("entrance_status") != "ok" or entrance_data["entrance_count"] > 0:
            bk_reason = ""
        elif not reachable:
            bk_reason = "No reachable unchecked locations or unexplored loading zones."
    goal = world.multiworld.has_beaten_game(result.state, world.player)
    progression = ["%s × %s" % (name, count) for name, count in sorted(result.prog_items.items())]
    return dict(
        status="unverified" if reasons else "ok",
        count=len(reachable),
        locations=reachable,
        location_regions=location_regions,
        message=" ".join(reasons),
        goal_reachable=bool(goal),
        goal_summary=("Go mode" if goal else "Not go mode") + (" · unverified" if reasons else ""),
        bk_reason=bk_reason,
        bk_shop_locations=bk_shops,
        details=reasons
        + [
            "Reachability uses installed UT/APWorld logic; it is not a completed check.",
            "Received items: %d" % len(ctx.items_received),
            "Progression inventory:",
        ]
        + progression,
        unknown_location_ids=sorted(unknown),
        source="installed Universal Tracker",
        game=world.game,
        seed=ctx.seed_name,
        slot=ctx.auth,
        received_items=len(ctx.items_received),
        **entrance_data
    )
