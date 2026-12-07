extends Node

signal update
signal timer_update
signal log(log_message: LogMessage)
signal load_complete
signal pre_save

signal broadcast(message: String, args: Dictionary)

var settings: Settings

var initialized := false
var connection_error := ""
var inventories := {}
var logged_deliveries := {}
var checked_locations := {}
var eligible_locations := {}

var items: Dictionary[String, int] = {}
var checks := 0
var total_checks := 0
var total_checks_counted_slots: Array[int] = []
var completed_games: Array[String] = []
var game_checks: Dictionary[String, int] = {}
var total_game_checks: Dictionary[String, int] = {}

var save: Save

var active_players: Array = []

var checksums := {}
var players: Array = []
var slot_data := {}
var room_slot_info: Dictionary = {}

var item_lookup: Dictionary[String, Dictionary]

var location_lookup: Dictionary[String, Dictionary]

var game_lookup: Dictionary[int, String] = {}


func _process(delta: float) -> void:
	if len(active_players) > 0:
		save.timer += delta

		for player in active_players:
			var game := get_slot_from_id(player)
			if game not in save.game_timer:
				save.game_timer[game] = 0.0
			save.game_timer[game] += delta

		timer_update.emit()


func _ready():
	tree_exiting.connect(on_quit)
	print("Loading settings and save...")
	on_load()
	if settings.games.is_empty():
		load_save()
		return

	print("Fetching Room Info")
	var socket := Socket.new(
		settings.archipelago_connection_data["url"],
		settings.archipelago_connection_data["password"]
	)
	add_child(socket)
	socket.inventory_received.connect(
		func(slot, packet):
			process_received_items(get_slot_id_from_name(slot), packet)
			update.emit()
	)
	socket.locations_received.connect(process_locations)
	socket.status_received.connect(
		func(slot, completed):
			if completed and slot not in completed_games:
				completed_games.append(slot)
			update.emit()
	)

	await socket.fetch_room_info()
	Save.select_room(
		settings.archipelago_connection_data["url"],
		str(socket.room_info.get("seed_name", "")),
		settings.games.keys()
	)
	load_save()
	for entry in save.log:
		if entry is LogMessage_Item:
			logged_deliveries[delivery_key(entry.sender_id, entry.receiver_id, entry.location_id)] = true
	if socket.room_info.has("version"):
		settings.archipelago_connection_data["version"] = socket.room_info["version"]
	for slot in settings.games:
		print("Building lookup for {0} ({1})".format([slot, settings.games[slot]]))
		await build_lookup(settings.games[slot], socket)
		game_checks[slot] = 0
		total_game_checks[slot] = 0

	for slot in settings.games:
		var game := settings.games[slot]
		print("Fetching inventory for {0}".format([slot]))
		var inventory := await socket.fetch_inventory(game, slot, checksums[game])
		if inventory == null or inventory.connected_packet.is_empty():
			connection_error = (
				"Could not connect to " + slot + ". Check the room password and slot in Settings."
			)
			update.emit()
			return
		process_connected(inventory.connected_packet)
		if inventory.received_items_packet != {}:
			process_received_items(get_slot_id_from_name(slot), inventory.received_items_packet)

	process_save()

	var watch_slot: String = settings.games.keys()[0]
	var watch_game: String = settings.games[watch_slot]
	print("Watching for updates on {0} ({1})".format([watch_slot, watch_game]))
	socket.watch_for_updates(watch_game, watch_slot, checksums[watch_game])
	socket.updates_received.connect(updates_received)
	initialized = true
	update.emit()
	load_complete.emit()
	print("Load complete")


func build_lookup(game: String, socket: Socket):
	if game in item_lookup:
		return

	var data_package = await get_data_package_for_game(game, socket)
	if data_package == {}:
		return
	item_lookup[game] = {} as Dictionary[int, String]
	for item in data_package["item_name_to_id"]:
		item_lookup[game][int(data_package["item_name_to_id"][item])] = item

	location_lookup[game] = {} as Dictionary[int, String]
	for location in data_package["location_name_to_id"]:
		location_lookup[game][int(data_package["location_name_to_id"][location])] = location

	checksums[game] = data_package["checksum"]


func get_data_package_for_game(game: String, socket: Socket) -> Dictionary:
	var override := settings.get_override_data_package_file_for_game(game)
	if override != {}:
		return override

	var data_package = await socket.fetch_data_package(game)
	if data_package == null:
		return {}
	return data_package


func process_connected(packet):
	if packet.get("slot_info") is Dictionary:
		room_slot_info = packet.slot_info
	var slot_id := int(packet["slot"])
	if slot_id in total_checks_counted_slots:
		return

	if players == []:
		players = packet["players"]

	slot_data[get_slot_from_id(slot_id)] = packet["slot_data"]

	total_checks_counted_slots.append(slot_id)

	process_locations(get_slot_from_id(slot_id), packet)


func is_location_excluded(slot_id: int, location_id: int) -> bool:
	var game_name := get_game_from_slot(slot_id)
	var excluded_locations := settings.get_excluded_locations_for_game(game_name)

	if excluded_locations == []:
		return false

	var location_name := get_location_name_from_id(slot_id, location_id)

	for excluded_location in excluded_locations:
		var r := RegEx.create_from_string(excluded_location)
		if r.search(location_name):
			return true

	return false


func process_locations(slot: String, packet: Dictionary):
	if not settings.games.has(slot):
		return

	if packet.has("missing_locations"):
		var eligible := {}
		var slot_id := get_slot_id_from_name(slot)
		for location in packet.get("missing_locations", []) + packet.get("checked_locations", []):
			var location_id := int(location)
			if not is_location_excluded(slot_id, location_id):
				eligible[location_id] = true
		eligible_locations[slot] = eligible
		total_game_checks[slot] = eligible.size()
		checked_locations[slot] = {}
	if not checked_locations.has(slot):
		checked_locations[slot] = {}
	for location in packet.get("checked_locations", []):
		checked_locations[slot][int(location)] = true
	var completed := 0
	for location_id in checked_locations[slot]:
		if eligible_locations.get(slot, {}).has(location_id):
			completed += 1
	game_checks[slot] = completed
	checks = 0
	total_checks = 0
	for configured_slot in settings.games:
		checks += game_checks.get(configured_slot, 0)
		total_checks += total_game_checks.get(configured_slot, 0)
	update.emit()


func check_progress(slot: String = "") -> String:
	var got := checks if slot.is_empty() else int(game_checks.get(slot, 0))
	var total := total_checks if slot.is_empty() else int(total_game_checks.get(slot, 0))
	var ready := (
		eligible_locations.size() == settings.games.size()
		if slot.is_empty()
		else eligible_locations.has(slot)
	)
	if not ready:
		return "Checks: connecting…"
	if total == 0:
		return "Checks: 0 / 0 · N/A"
	return (
		"Checks: %d / %d · %d remaining · %.1f%%"
		% [got, total, maxi(0, total - got), 100.0 * got / total]
	)


func process_received_items(slot_id: int, packet):
	var slot := get_slot_from_id(slot_id)
	var inventory: Array = inventories.get(slot, [])
	var index := int(packet.get("index", 0))
	if index == 0:
		inventory = []
	elif index > inventory.size():
		push_warning("Inventory packet gap for " + slot)
		return
	inventory.resize(index)
	inventory.append_array(packet.get("items", []))
	inventories[slot] = inventory
	for key in items.keys():
		if key.begins_with(slot + "::"):
			items.erase(key)
	for item in inventory:
		get_item(slot_id, int(item["item"]))
		if int(item.get("player", 0)) > 0 and int(item.get("location", -1)) > 0:
			var entry := LogMessage_Item.new(
				-1.0,
				-1.0 if index == 0 else save.timer,
				int(item["player"]),
				slot_id,
				int(item["location"]),
				int(item["item"]),
				int(item.get("flags", 0))
			)
			record_delivery(entry)


func updates_received(updates: Array[Socket.Update]):
	for update in updates:
		update_received(update)
		log_update(update)

	update.emit()


func update_received(update: Socket.Update):
	if update is Socket.Update_Player:
		var up := update as Socket.Update_Player
		if up.update_type == Socket.Update_Player.Player_Update_Type.Join:
			active_players.append(up.slot)
		elif up.update_type == Socket.Update_Player.Player_Update_Type.Part:
			active_players.erase(up.slot)
	elif update is Socket.Update_Goal:
		active_players.erase(update.slot)


func get_item(slot_id: int, item_id: int):
	var slot_name := get_slot_from_id(slot_id)

	var item_name := get_item_name_from_id(slot_id, item_id)
	var item_code := "{0}::{1}".format([slot_name, item_name])
	if item_code not in items:
		items[item_code] = 0

	items[item_code] += 1


func delivery_key(sender: int, receiver: int, location: int) -> String:
	return "%d:%d:%d" % [sender, receiver, location]


func record_delivery(entry: LogMessage_Item):
	var key := delivery_key(entry.sender_id, entry.receiver_id, entry.location_id)
	if logged_deliveries.has(key):
		return
	logged_deliveries[key] = true
	save.log.append(entry)
	if initialized:
		log.emit(entry)


func log_update(update: Socket.Update):
	var log_object := LogMessage.from_update(update)
	if log_object == null:
		return

	if log_object is LogMessage_Item:
		record_delivery(log_object)
		return
	process_log_entry(log_object)

	save.log.append(log_object)
	log.emit(log_object)


func get_player_name_from_id(id: int) -> String:
	for player in players:
		if int(player["slot"]) == id:
			return player["alias"]

	return "Someone"


func get_game_from_slot(id: int) -> String:
	if game_lookup.has(id):
		return game_lookup[id]
	# Feed events can refer to any room slot, including untracked players
	# and the server. Only selected games have name lookup tables loaded.
	var info: Dictionary = room_slot_info.get(str(id), room_slot_info.get(id, {}))
	var game: String = str(info.get("game", settings.games.get(get_slot_from_id(id), "")))
	if not game.is_empty():
		game_lookup[id] = game
	return game


func get_slot_id_from_name(name: String) -> int:
	for player in players:
		if player["name"] == name:
			return int(player["slot"])

	return -1


func get_slot_from_id(id: int) -> String:
	for player in players:
		if int(player["slot"]) == id:
			return player["name"]

	return "Someone"


func get_item_name_from_id(slot_id: int, item_id: int) -> String:
	var game := get_game_from_slot(slot_id)

	if item_lookup.has(game) and item_lookup[game].has(item_id):
		return item_lookup[game][item_id]

	return "Something"


func get_location_name_from_id(slot_id: int, location_id: int) -> String:
	var game := get_game_from_slot(slot_id)

	if location_lookup.has(game) and location_lookup[game].has(location_id):
		return location_lookup[game][location_id]

	return "Somewhere"


func get_item_count(code: String) -> int:
	if code in items:
		return items[code]

	return 0


var generated_slot_colors: Dictionary = {}


func get_color_for_slot(slot: String) -> Color:
	if slot in settings.custom_slot_colors:
		return settings.custom_slot_colors[slot]
	if generated_slot_colors.is_empty():
		var stored := FileAccess.open("user://slot-colors.json", FileAccess.READ)
		if stored:
			var parsed = JSON.parse_string(stored.get_as_text())
			if parsed is Dictionary:
				generated_slot_colors = parsed
	if not generated_slot_colors.has(slot):
		var used: Array[Color] = []
		for configured_slot in settings.games:
			if settings.custom_slot_colors.has(configured_slot):
				used.append(settings.custom_slot_colors[configured_slot])
			elif generated_slot_colors.has(configured_slot):
				used.append(Color(generated_slot_colors[configured_slot]))
		var best := Color.from_hsv(randf(), 0.55, 1.0)
		var best_distance := -1.0
		for attempt in range(96):
			var candidate := Color.from_hsv(randf(), 0.55, 1.0)
			var distance := 1.0
			for existing in used:
				var hue_gap: float = absf(candidate.h - existing.h)
				distance = minf(distance, minf(hue_gap, 1.0 - hue_gap))
			if distance > best_distance:
				best = candidate
				best_distance = distance
		generated_slot_colors[slot] = best.to_html(false)
		var output := FileAccess.open("user://slot-colors.json", FileAccess.WRITE)
		if output:
			output.store_string(JSON.stringify(generated_slot_colors))
	return Color(generated_slot_colors[slot])


func on_load():
	load_settings()


func on_quit():
	flush_save()


func flush_save():
	if save == null:
		return
	pre_save.emit()
	save.save()


func load_settings():
	var settings_data := Save.load_file("APSettings.json")
	if settings_data == {}:
		return

	settings = Settings.new(settings_data)


func load_save():
	save = Save.load()
	timer_update.emit()


func process_save():
	for log in save.log:
		process_log_entry(log)


func process_log_entry(log_message: LogMessage):
	if log_message is LogMessage_SlotEvent and log_message.type == LogMessage_SlotEvent.TYPE.GOAL:
		completed_games.append(get_slot_from_id(log_message.slot))


func loaded():
	if initialized:
		return

	await load_complete
