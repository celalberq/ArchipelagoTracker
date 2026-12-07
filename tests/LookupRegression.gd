extends Node
var failed := false
func check(value: bool, message: String):
	if not value:
		failed = true
		push_error(message)
func _ready():
	call_deferred("run_checks")
func run_checks():
	Counter.players = [{"slot": 1, "name": "Tracked", "alias": "Tracked"},
		{"slot": 999, "name": "Untracked", "alias": "Untracked"}]
	Counter.settings.games["Tracked"] = "Known game"
	Counter.room_slot_info = {"999": {"game": "Other game"}, 2: {"game": "Known game"}}
	Counter.item_lookup["Known game"] = {10: "Known item"}
	Counter.location_lookup["Known game"] = {20: "Known location"}
	check(Counter.get_location_name_from_id(999, 42) == "Somewhere", "Untracked location must not crash")
	check(Counter.get_item_name_from_id(999, 42) == "Something", "Untracked item must not crash")
	check(Counter.get_game_from_slot(999) == "Other game", "Resolve untracked room metadata")
	check(Counter.get_game_from_slot(2) == "Known game", "Accept integer slot keys")
	check(Counter.get_location_name_from_id(1, 20) == "Known location", "Keep known location names")
	check(Counter.get_item_name_from_id(1, 10) == "Known item", "Keep known item names")
	check(Counter.get_location_name_from_id(1, 999) == "Somewhere", "Handle unknown location IDs")
	check(Counter.get_item_name_from_id(0, -1) == "Something", "Handle server items")
	check(Counter.get_location_name_from_id(1234, 99) == "Somewhere", "Handle absent slots")
	var feed = load("res://LayoutTool/LayoutTool_Log.gd").new()
	feed.print_excluded_locations = true
	for sender in [0, 1, 999, 1234]:
		for receiver in [0, 1, 999, 1234]:
			feed.print_item(LogMessage_Item.new(-1, -1, sender, receiver, 20, 10, 0))
	check(feed.full_text.contains("Known item") and feed.full_text.contains("Somewhere"), "Render mixed tracked/untracked deliveries")
	feed.free()
	print("FAIL: lookup regression" if failed else "PASS: missing-game lookup and 16 mixed item-feed deliveries")
	get_tree().quit(1 if failed else 0)
