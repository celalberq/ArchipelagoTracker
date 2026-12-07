extends AcceptDialog

var fields := {}
var error_label: Label
var player_list: VBoxContainer
var player_search: LineEdit
var player_summary: Label
var import_button: Button
var player_rows := []
var selection_url := ""
var import_peer: WebSocketPeer
var import_started := 0
var import_url := ""
var import_slot := ""
var import_password := ""
var importing := false
var launcher_picker: FileDialog
var yaml_picker: FileDialog
var yaml_folder_picker: FileDialog


func _ready():
	title = "Universal Tracker settings"
	min_size = Vector2i(620, 620)
	get_ok_button().text = "Close"
	close_requested.connect(hide)
	canceled.connect(hide)
	confirmed.connect(hide)
	visibility_changed.connect(
		func():
			if not visible:
				stop_import()
	)
	window_input.connect(
		func(event):
			if event.is_action_pressed("ui_cancel"):
				hide()
	)
	var content := VBoxContainer.new()
	add_child(content)
	for entry in [
		["executable_path", "Archipelago launcher"],
		["server", "Server (ws:// or wss:// host)"],
		["port", "Port"],
		["refresh_interval", "Refresh interval in seconds (0.5–60)"],
		["yaml", "Player YAMLs"]
	]:
		var label := Label.new()
		label.text = entry[1]
		content.add_child(label)
		var field := LineEdit.new()
		var row := HBoxContainer.new()
		content.add_child(row)
		field.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		row.add_child(field)
		fields[entry[0]] = field
		if entry[0] == "executable_path" or entry[0] == "yaml":
			var browse := Button.new()
			browse.text = "Browse…"
			row.add_child(browse)
			browse.pressed.connect(
				browse_launcher if entry[0] == "executable_path" else browse_yaml_folder
			)
		if entry[0] == "yaml":
			field.placeholder_text = "Automatic: Archipelago / Players"
			field.tooltip_text = "Leave blank to use the selected Archipelago installation's Players folder."
			var import_yaml := Button.new()
			import_yaml.text = "Import YAMLs…"
			import_yaml.tooltip_text = "Choose player YAML files to copy into this tracker's RoomYAMLs folder."
			row.add_child(import_yaml)
			import_yaml.pressed.connect(browse_yaml_files)
	launcher_picker = make_picker("Choose ArchipelagoLauncher.exe", FileDialog.FILE_MODE_OPEN_FILE)
	launcher_picker.filters = PackedStringArray(["*.exe ; Windows applications"])
	launcher_picker.file_selected.connect(select_launcher)
	yaml_picker = make_picker("Import player YAMLs", FileDialog.FILE_MODE_OPEN_FILES)
	yaml_picker.filters = PackedStringArray(["*.yaml,*.yml ; Player YAML files"])
	yaml_picker.files_selected.connect(import_yaml_files)
	yaml_folder_picker = make_picker("Choose player YAML folder", FileDialog.FILE_MODE_OPEN_DIR)
	yaml_folder_picker.dir_selected.connect(func(path: String): fields.yaml.text = path)
	var import_row := HBoxContainer.new()
	content.add_child(import_row)
	var slot := LineEdit.new()
	slot.placeholder_text = "Any one slot in the room"
	slot.tooltip_text = "Only one slot name is needed to import every player and exact game name."
	slot.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	fields.import_slot = slot
	import_row.add_child(slot)
	var password := LineEdit.new()
	password.placeholder_text = "Room password (if any)"
	password.secret = true
	password.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	fields.password = password
	import_row.add_child(password)
	import_button = Button.new()
	import_button.text = "Import from room"
	import_button.pressed.connect(import_players)
	import_row.add_child(import_button)
	player_search = LineEdit.new()
	player_search.placeholder_text = "Filter players or games — e.g. Cll-"
	player_search.text_changed.connect(func(_text): filter_players())
	content.add_child(player_search)
	var actions := HBoxContainer.new()
	content.add_child(actions)
	for label in ["Select shown", "Clear selection"]:
		var button := Button.new()
		button.text = label
		actions.add_child(button)
		button.pressed.connect(set_selection.bind(label == "Select shown"))
	player_summary = Label.new()
	player_summary.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	player_summary.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	actions.add_child(player_summary)
	var scroll := ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.custom_minimum_size.y = 150
	content.add_child(scroll)
	player_list = VBoxContainer.new()
	player_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(player_list)
	error_label = Label.new()
	error_label.custom_minimum_size = Vector2(580, 40)
	error_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	content.add_child(error_label)
	var apply := Button.new()
	apply.text = "Save and restart application"
	apply.pressed.connect(save_settings)
	content.add_child(apply)
	set_process(false)


func make_picker(caption: String, mode: FileDialog.FileMode) -> FileDialog:
	var picker := FileDialog.new()
	picker.title = caption
	picker.access = FileDialog.ACCESS_FILESYSTEM
	picker.file_mode = mode
	add_child(picker)
	return picker


func players_directory() -> String:
	var executable: String = fields.executable_path.text.strip_edges()
	return executable.get_base_dir().path_join("Players") if not executable.is_empty() else ""


func show_picker(picker: FileDialog, directory: String):
	if DirAccess.dir_exists_absolute(directory):
		picker.current_dir = directory
	picker.popup_centered(Vector2i(760, 540))


func browse_launcher():
	var current: String = fields.executable_path.text.strip_edges()
	show_picker(
		launcher_picker,
		(
			current.get_base_dir()
			if not current.is_empty()
			else OS.get_environment("ProgramData").path_join("Archipelago")
		)
	)


func select_launcher(path: String):
	var previous_players := players_directory()
	fields.executable_path.text = path
	if fields.yaml.text.is_empty() or fields.yaml.text == previous_players:
		fields.yaml.text = players_directory()
	error_label.text = "Launcher selected. Player YAMLs are read from its Players folder; you can also import specific files."


func browse_yaml_folder():
	var directory: String = fields.yaml.text.strip_edges()
	if directory.is_empty():
		directory = players_directory()
	elif not directory.is_absolute_path():
		directory = Save.data_path(directory)
	show_picker(yaml_folder_picker, directory)


func browse_yaml_files():
	show_picker(yaml_picker, players_directory())


func import_yaml_files(paths: PackedStringArray):
	if paths.is_empty():
		return
	var destination := Save.data_path("RoomYAMLs")
	var names := {}

	for path in paths:
		var name := path.get_file()
		if (
			path.get_extension().to_lower() not in ["yaml", "yml"]
			or not FileAccess.file_exists(path)
		):
			error_label.text = "Select existing .yaml or .yml player files."
			return
		var target := destination.path_join(name)
		if (
			names.has(name.to_lower())
			or (
				FileAccess.file_exists(target)
				and FileAccess.get_sha256(path) != FileAccess.get_sha256(target)
			)
		):
			error_label.text = (
				"A different YAML named "
				+ name
				+ " already exists. Rename the file or browse to its folder instead."
			)
			return
		names[name.to_lower()] = true
	var err := DirAccess.make_dir_recursive_absolute(destination)
	if err != OK:
		error_label.text = "Could not create RoomYAMLs: " + error_string(err)
		return
	for path in paths:
		var target := destination.path_join(path.get_file())
		if FileAccess.file_exists(target):
			continue
		err = DirAccess.copy_absolute(path, target)
		if err != OK:
			error_label.text = "Could not import " + path.get_file() + ": " + error_string(err)
			return
	fields.yaml.text = destination
	error_label.text = (
		"Imported %d player YAMLs into RoomYAMLs. Save and restart to use them; files are matched by player name."
		% paths.size()
	)


static func normalize_slot_info(info: Dictionary) -> Array:
	var players := []
	for id in info:
		var value = info[id]
		var name := ""
		var game := ""
		var type := -1
		if value is Array and value.size() >= 3:
			name = str(value[0])
			game = str(value[1])
			type = int(value[2])
		elif value is Dictionary:
			name = str(value.get("name", ""))
			game = str(value.get("game", ""))
			type = int(value.get("type", -1))

		if type == 1 and not name.is_empty() and not game.is_empty():
			players.append({"slot": name, "game": game})
	players.sort_custom(func(a, b): return str(a.slot).naturalnocasecmp_to(str(b.slot)) < 0)
	return players


func endpoint() -> String:
	var server: String = fields.server.text.strip_edges().trim_suffix("/")
	var port: String = fields.port.text.strip_edges()
	if server.is_empty() or not port.is_valid_int() or int(port) < 1 or int(port) > 65535:
		return ""
	if not server.begins_with("ws://") and not server.begins_with("wss://"):
		server = "wss://" + server
	return server + ":" + port


func detect_launcher(configured: String) -> String:
	var output: Array = []
	var script := Save.app_path("runtime/Resolve-Dependency.ps1")
	var arguments := PackedStringArray(
		[
			"-NoProfile",
			"-NonInteractive",
			"-ExecutionPolicy",
			"Bypass",
			"-File",
			script,
			"-Kind",
			"archipelago",
			"-AppRoot",
			Save.app_path().trim_suffix("/"),
			"-Configured",
			configured
		]
	)
	var result := OS.execute("powershell.exe", arguments, output, false, false)
	if result == 0 and not output.is_empty():
		return str(output[0]).strip_edges()
	return ""


func show_settings():
	stop_import()
	var config := Save.load_file("APSettings.json")
	var ut: Dictionary = config.get("universal_tracker", {})
	fields.executable_path.text = detect_launcher(str(ut.get("executable_path", "")))
	fields.refresh_interval.text = str(ut.get("refresh_interval", 2))
	fields.yaml.text = config.get("tracker_yaml_directory", "")
	var url: String = str(config.archipelago_connection_data.url).trim_suffix("/")
	var split := url.rfind(":")
	fields.server.text = url.left(split)
	fields.port.text = url.substr(split + 1)
	fields.password.text = str(config.archipelago_connection_data.get("password", ""))
	var configured: Array = config.get("games", [])
	fields.import_slot.text = str(configured[0].slot) if not configured.is_empty() else ""
	player_search.text = ""
	var players: Array = configured
	if (
		url == str(Counter.settings.archipelago_connection_data.url).trim_suffix("/")
		and not Counter.room_slot_info.is_empty()
	):
		players = normalize_slot_info(Counter.room_slot_info)
	populate_players(players, configured)
	selection_url = endpoint()
	error_label.text = "Choose the players to track. Import loads all room players; game names are filled automatically."
	popup_centered(Vector2i(680, 730))
	if fields.executable_path.text.is_empty():
		error_label.text = "Archipelago was not found automatically. Choose its launcher to continue."
		browse_launcher.call_deferred()


func populate_players(players: Array, selected: Array):
	for child in player_list.get_children():
		player_list.remove_child(child)
		child.queue_free()
	player_rows.clear()
	var chosen := {}
	for entry in selected:
		chosen[str(entry.slot)] = str(entry.game)
	for entry in players:
		var box := CheckBox.new()
		box.text = str(entry.slot) + " · " + str(entry.game)
		box.tooltip_text = box.text
		box.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
		box.button_pressed = chosen.get(str(entry.slot), "") == str(entry.game)
		box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		box.toggled.connect(func(_on): update_selection_count())
		player_list.add_child(box)
		player_rows.append({"button": box, "slot": str(entry.slot), "game": str(entry.game)})
	filter_players()


func selected_games() -> Array:
	var games := []
	for row in player_rows:
		if row.button.button_pressed:
			games.append({"slot": row.slot, "game": row.game})
	return games


func filter_players():
	var query := player_search.text.strip_edges().to_lower()
	for row in player_rows:
		row.button.visible = (
			query.is_empty() or (row.slot + " " + row.game).to_lower().contains(query)
		)
	update_selection_count()


func update_selection_count():
	player_summary.text = "%d selected / %d players" % [selected_games().size(), player_rows.size()]


func set_selection(select_shown: bool):
	for row in player_rows:
		if not select_shown or row.button.visible:
			row.button.button_pressed = select_shown
	update_selection_count()


func import_players():
	stop_import()
	import_url = endpoint()
	import_slot = fields.import_slot.text.strip_edges()
	import_password = fields.password.text
	if import_url.is_empty() or import_slot.is_empty():
		error_label.text = "Enter the server, port, and any one slot name from that room. No game name is needed."
		return
	import_peer = WebSocketPeer.new()
	import_peer.inbound_buffer_size = 4 * 1024 * 1024
	var err := import_peer.connect_to_url(import_url)
	if err != OK:
		error_label.text = "Could not start the room connection: " + error_string(err)
		return
	importing = true
	import_started = Time.get_ticks_msec()
	import_button.disabled = true
	error_label.text = "Loading room players…"
	set_process(true)


func stop_import():
	importing = false
	set_process(false)
	if import_peer != null:
		import_peer.close()
		import_peer = null
	if import_button != null:
		import_button.disabled = false
	import_password = ""


func _process(_delta):
	if not importing:
		return
	import_peer.poll()
	if Time.get_ticks_msec() - import_started > 15000:
		error_label.text = "Room import timed out. Check the server and port; your current selections are unchanged."
		stop_import()
		return
	if import_peer.get_ready_state() == WebSocketPeer.STATE_CLOSED:
		error_label.text = "Room connection closed. Check the address and network; your selections are unchanged."
		stop_import()
		return
	while import_peer != null and import_peer.get_available_packet_count() > 0:
		var packets = JSON.parse_string(import_peer.get_packet().get_string_from_utf8())
		if not packets is Array:
			continue
		for packet in packets:
			if not packet is Dictionary:
				continue
			if packet.get("cmd") == "RoomInfo":
				import_peer.send_text(
					JSON.stringify(
						[
							{
								"cmd": "Connect",
								"game": "",
								"name": import_slot,
								"password": import_password,
								"uuid": "godot-room-import-" + str(OS.get_process_id()),
								"version": {"major": 0, "minor": 6, "build": 7, "class": "Version"},
								"tags": ["Tracker", "NoText"],
								"items_handling": 0,
								"slot_data": false
							}
						]
					)
				)
			elif packet.get("cmd") == "Connected":
				var players := normalize_slot_info(packet.get("slot_info", {}))
				if players.is_empty():
					error_label.text = "The room did not provide any player slots. Current selections are unchanged."
				else:
					var selected: Array = selected_games() if selection_url == import_url else []
					populate_players(players, selected)
					selection_url = import_url
					error_label.text = (
						"Imported %d players. Filter by your name, then Select shown, or tick individual players."
						% players.size()
					)
				stop_import()
				return
			elif packet.get("cmd") == "ConnectionRefused":
				error_label.text = (
					"Import refused: "
					+ str(packet.get("errors", []))
					+ ". Check the slot name and password."
				)
				stop_import()
				return


func save_settings():
	var config := Save.load_file("APSettings.json")
	var games := selected_games()
	var seen := {}
	for entry in games:
		var slot: String = entry.slot
		if seen.has(slot.validate_filename().to_lower()):
			error_label.text = "Selected slot names conflict as local filenames. Select only one of the conflicting names."
			return
		seen[slot.validate_filename().to_lower()] = true
	var interval: String = fields.refresh_interval.text
	var url := endpoint()
	if (
		games.is_empty()
		or not interval.is_valid_float()
		or float(interval) < 0.5
		or float(interval) > 60
		or url.is_empty()
	):
		error_label.text = "Select at least one player, a valid server/port, and a refresh interval of 0.5–60."
		return
	if url != selection_url:
		error_label.text = "The server changed. Import players from the new room before saving."
		return
	if importing:
		error_label.text = "Wait for the room import to finish before saving."
		return
	if not FileAccess.file_exists(fields.executable_path.text):
		error_label.text = "The Archipelago executable does not exist."
		return
	Save.save_file("backups/settings-" + str(Time.get_unix_time_from_system()) + ".json", config)
	config.games = games
	config.archipelago_connection_data.url = url
	config.archipelago_connection_data.password = fields.password.text
	config.tracker_yaml_directory = fields.yaml.text.strip_edges()
	config.universal_tracker = {
		"executable_path": fields.executable_path.text.strip_edges(),
		"refresh_interval": float(interval)
	}
	Save.save_file("APSettings.json", config)
	var restart_args := PackedStringArray(["--resolution", "700x700"])
	if OS.has_feature("editor"):
		restart_args.append_array(
			PackedStringArray(["--path", ProjectSettings.globalize_path("res://")])
		)
	var pid := OS.create_process(OS.get_executable_path(), restart_args)
	if pid > 0:
		get_tree().quit()
	else:
		error_label.text = "Saved. Close and reopen the application to apply settings."
