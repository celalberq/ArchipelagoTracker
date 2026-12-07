extends VBoxContainer

signal logic_updated(slot: String, data: Dictionary, available: bool)

var rows := {}
var game_grid: GridContainer
var compact_games := false
var compact_toggle: CheckButton
var bridge_pid := -1
var session_id := str(Time.get_unix_time_from_system())
var status_label: Label
var overall_checks: Label
var overall_bar: ProgressBar
var requirement_data := {}
var short_names := {
	"Pokemon FireRed and LeafGreen": "Pokemon FireRed",
	"Paper Mario: The Thousand-Year Door": "Paper Mario: TTYD"
}


func _ready():
	var settings_button := Button.new()
	settings_button.text = "Settings"
	var toolbar: HBoxContainer = get_node("../../../Toolbar")
	toolbar.add_theme_constant_override("separation", 6)

	var settings_panel = load("res://LayoutTool/UniversalTrackerSettings.gd").new()
	add_child(settings_panel)
	settings_button.pressed.connect(settings_panel.show_settings)
	var pop_panel = load("res://LayoutTool/PopTrackerLauncher.gd").new()
	add_child(pop_panel)
	var pop_button := Button.new()
	pop_button.text = "PopTracker"
	pop_button.pressed.connect(pop_panel.show_launcher)
	toolbar.add_child(pop_button)
	toolbar.add_child(settings_button)
	pop_button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	settings_button.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var overall_panel := PanelContainer.new()
	overall_panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var overall_style := StyleBoxFlat.new()
	overall_style.bg_color = Color.WHITE
	overall_style.border_color = Color("d6d6d6")
	overall_style.set_border_width_all(1)
	overall_style.set_corner_radius_all(4)
	overall_style.content_margin_left = 12
	overall_style.content_margin_right = 12
	overall_style.content_margin_top = 8
	overall_style.content_margin_bottom = 8
	overall_panel.add_theme_stylebox_override("panel", overall_style)
	add_child(overall_panel)
	var overall_content := VBoxContainer.new()
	overall_content.add_theme_constant_override("separation", 4)
	overall_panel.add_child(overall_content)
	var overall_title := Label.new()
	overall_title.text = "All games"
	overall_title.add_theme_color_override("font_color", Color("b32626"))
	overall_title.add_theme_font_size_override("font_size", 20)
	overall_content.add_child(overall_title)
	overall_checks = Label.new()
	overall_checks.text = "Checks: connecting…"
	overall_checks.add_theme_color_override("font_color", Color("161616"))
	overall_checks.add_theme_font_size_override("font_size", 18)
	overall_checks.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	overall_content.add_child(overall_checks)
	overall_bar = ProgressBar.new()
	overall_bar.custom_minimum_size.y = 8
	overall_bar.show_percentage = false
	overall_bar.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var overall_track := StyleBoxFlat.new()
	overall_track.bg_color = Color("e6e6e6")
	overall_track.set_corner_radius_all(4)
	overall_bar.add_theme_stylebox_override("background", overall_track)
	var overall_fill := StyleBoxFlat.new()
	overall_fill.bg_color = Color("b32626")
	overall_fill.set_corner_radius_all(4)
	overall_bar.add_theme_stylebox_override("fill", overall_fill)
	overall_content.add_child(overall_bar)
	var heading := HBoxContainer.new()
	add_child(heading)
	var title := Label.new()
	title.text = "GAME PROGRESS  ·  checks and requirements"
	title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	title.add_theme_font_size_override("font_size", 13)
	heading.add_child(title)
	var logic_heading := Label.new()
	logic_heading.text = "IN LOGIC"
	logic_heading.custom_minimum_size.x = 100
	logic_heading.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	logic_heading.add_theme_font_size_override("font_size", 13)
	heading.add_child(logic_heading)
	compact_games = Counter.settings.games.size() > 4
	compact_toggle = CheckButton.new()
	compact_toggle.text = "Compact games"
	compact_toggle.button_pressed = compact_games
	compact_toggle.tooltip_text = "Wrap game cards into columns; goal details remain in tooltips."
	heading.add_child(compact_toggle)
	logic_heading.hide()
	title.text = "GAME PROGRESS · IN LOGIC"
	game_grid = GridContainer.new()
	game_grid.name = "GameGrid"
	game_grid.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	game_grid.add_theme_constant_override("h_separation", 6)
	game_grid.add_theme_constant_override("v_separation", 4)
	add_child(game_grid)
	compact_toggle.toggled.connect(
		func(enabled: bool):
			compact_games = enabled
			update_game_layout()
			refresh()
	)
	resized.connect(update_game_layout)
	for slot in Counter.settings.games:
		var line := HBoxContainer.new()
		line.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		game_grid.add_child(line)
		var panel := PanelContainer.new()
		panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var color: Color = Counter.get_color_for_slot(slot)
		var style := StyleBoxFlat.new()
		style.bg_color = Color(color.r * 0.19, color.g * 0.19, color.b * 0.19)
		style.border_color = color.darkened(0.4)
		style.set_border_width_all(1)
		style.set_corner_radius_all(4)
		style.content_margin_left = 9
		style.content_margin_right = 9
		style.content_margin_top = 4
		style.content_margin_bottom = 4
		panel.add_theme_stylebox_override("panel", style)
		line.add_child(panel)
		var content := VBoxContainer.new()
		content.add_theme_constant_override("separation", 1)
		content.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var card_row := HBoxContainer.new()
		panel.add_child(card_row)
		card_row.add_child(content)
		var bk := Label.new()
		bk.text = "BK"
		bk.add_theme_font_size_override("font_size", 18)
		bk.add_theme_color_override("font_color", color.lightened(0.3))
		bk.hide()
		card_row.add_child(bk)
		var label := Label.new()
		var game: String = Counter.settings.games[slot]
		label.text = short_names.get(game, game)
		label.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
		label.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		label.tooltip_text = slot + " · " + game
		label.add_theme_color_override("font_color", color)
		label.add_theme_font_size_override("font_size", 14)
		content.add_child(label)
		var check_label := Label.new()
		check_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		check_label.text = "Checks: connecting…"
		check_label.add_theme_font_size_override("font_size", 13)
		content.add_child(check_label)
		var counts := Label.new()
		counts.text = "Connecting…"
		counts.add_theme_font_size_override("font_size", 13)
		counts.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		content.add_child(counts)
		var bar := ProgressBar.new()
		bar.custom_minimum_size.y = 4
		bar.show_percentage = false
		var fill := StyleBoxFlat.new()
		fill.bg_color = color
		bar.add_theme_stylebox_override("fill", fill)
		content.add_child(bar)
		var logic := Label.new()
		logic.custom_minimum_size.x = 100
		logic.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		logic.text = "…"
		logic.add_theme_font_size_override("font_size", 18)
		logic.tooltip_text = "Unchecked locations reachable according to Universal Tracker."
		line.add_child(logic)
		rows[slot] = {
			"counts": counts,
			"bar": bar,
			"logic": logic,
			"checks": check_label,
			"label": label,
			"bk": bk
		}
	update_game_layout.call_deferred()
	status_label = Label.new()
	status_label.text = "Connecting to room…"
	status_label.add_theme_font_size_override("font_size", 11)
	status_label.modulate = Color("b6bdc9")
	add_child(status_label)
	status_label.hide()
	Counter.update.connect(refresh)
	refresh()
	if Counter.settings.games.is_empty():
		overall_checks.text = "Open Settings to connect your room and select players."
		settings_panel.show_settings.call_deferred()
		return
	start_bridge()
	var timer := Timer.new()
	timer.wait_time = 0.25
	timer.timeout.connect(refresh_logic)
	add_child(timer)
	timer.start()


func update_game_layout():
	if game_grid == null:
		return
	game_grid.columns = maxi(1, int(size.x / 300.0)) if compact_games else 1
	for slot in rows:
		rows[slot].counts.visible = not compact_games
		rows[slot].logic.custom_minimum_size.x = 48 if compact_games else 100
		rows[slot].logic.add_theme_font_size_override("font_size", 14 if compact_games else 18)


func count_items(slot: String, names: Array, unique := false) -> int:
	var result := 0
	for item in names:
		var count := Counter.get_item_count(slot + "::" + str(item))
		result += mini(count, 1) if unique else count
	return result


func goal(slot: String) -> Dictionary:
	var done: bool = slot in Counter.completed_games
	var data: Dictionary = requirement_data.get(slot, {})
	var text: String = str(data.get("goal_summary", "Waiting for game logic…")).replace(
		" · unverified", ""
	)
	text = text.replace("UT goal not reachable", "Not go mode").replace(
		"UT goal reachable", "Go mode"
	)
	if done:
		text += " · Goal complete ✓"
	return {"text": text, "got": int(done), "need": 1}


func metric(label: String, got: int, needed: int) -> Dictionary:
	return {"text": "%s %d/%d" % [label, got, needed], "got": got, "need": needed}


func refresh():
	if not Counter.connection_error.is_empty():
		overall_checks.text = Counter.connection_error
		return
	if not Counter.initialized and Counter.eligible_locations.is_empty():
		return
	overall_checks.text = Counter.check_progress()
	var overall_ready: bool = Counter.eligible_locations.size() == Counter.settings.games.size()
	overall_bar.value = (
		100.0 * Counter.checks / maxi(1, Counter.total_checks) if overall_ready else 0.0
	)
	for slot in rows:
		rows[slot].checks.text = Counter.check_progress(slot)
		if compact_games and Counter.eligible_locations.has(slot):
			var checked := int(Counter.game_checks.get(slot, 0))
			var total := int(Counter.total_game_checks.get(slot, 0))
			rows[slot].checks.text = (
				"%d / %d checks · %d left" % [checked, total, maxi(0, total - checked)]
			)
		rows[slot].checks.tooltip_text = Counter.check_progress(slot)
		var value := goal(slot)
		rows[slot].counts.text = value.text
		rows[slot].label.tooltip_text = (
			slot + " · " + Counter.settings.games[slot] + "\n" + value.text
		)
		rows[slot].bar.value = (
			100.0
			* int(Counter.game_checks.get(slot, 0))
			/ maxi(1, int(Counter.total_game_checks.get(slot, 0)))
		)
		rows[slot].counts.tooltip_text = (
			"\n"
			. join(
				PackedStringArray(
					(
						requirement_data
						. get(slot, {})
						. get(
							"details",
							[
								"Requirements are unavailable until the game integration reconstructs this room."
							]
						)
					)
				)
			)
		)


func start_bridge():
	var output_dir := Save.data_path("tracker_status")
	DirAccess.make_dir_recursive_absolute(output_dir)
	var args := PackedStringArray(
		[
			"-NoProfile",
			"-NonInteractive",
			"-WindowStyle",
			"Hidden",
			"-ExecutionPolicy",
			"Bypass",
			"-File",
			Save.app_path("runtime/LogicBridge.ps1"),
			"-CounterRoot",
			Save.app_path(),
			"-DataRoot",
			Save.data_path(),
			"-ParentId",
			str(OS.get_process_id()),
			"-Session",
			session_id
		]
	)
	bridge_pid = OS.create_process("powershell.exe", args, false)
	status_label.text = "Universal Tracker: calculating reachable checks…"
	if bridge_pid < 0:
		status_label.text = "Universal Tracker could not start."


func refresh_logic():
	var ready := 0
	for slot in rows:
		var data := Save.load_file(
			"tracker_status/" + session_id + "/" + slot.validate_filename() + ".json"
		)
		var valid: bool = data.get("session", "") == session_id
		var fresh: bool = (
			Time.get_unix_time_from_system() - float(data.get("updated", 0))
			< maxf(
				10.0,
				(
					float(
						Save.load_file("APSettings.json").get("universal_tracker", {}).get(
							"refresh_interval", 2
						)
					)
					* 3.0
				)
			)
		)
		if valid and fresh and (data.get("status") in ["ok", "unverified"] and data.has("count")):
			requirement_data[slot] = data
		else:
			requirement_data.erase(slot)
		if not fresh or not valid:
			data = {
				"status": "stale",
				"message": "No fresh UT output. Check settings and tracker_status logs."
			}
		logic_updated.emit(
			slot,
			data,
			valid and fresh and (data.get("status") in ["ok", "unverified"] and data.has("count"))
		)
		if valid and fresh and (data.get("status") in ["ok", "unverified"] and data.has("count")):
			rows[slot].logic.text = str(int(data.get("count", 0)))
			var bk_reason: String = data.get(
				"bk_reason", "No reachable unchecked locations." if int(data.count) == 0 else ""
			)
			var badge_text := "BK"
			var badge_tooltip := bk_reason
			if data.get("entrance_status", "") == "ok" and int(data.get("entrance_count", 0)) > 0:
				badge_text = "!"
				badge_tooltip = (
					"Unexplored loading zones available: %d\n" % int(data.entrance_count)
					+ "\n".join(data.get("entrances", []))
				)
			update_badge(rows[slot].bk, badge_text, badge_tooltip)
			rows[slot].logic.add_theme_font_size_override("font_size", 14 if compact_games else 18)
			rows[slot].logic.modulate = Color("b8ef86")
			rows[slot].logic.tooltip_text = (
				"Universal Tracker · unchecked reachable locations\nConnection checked %d seconds ago"
				% int(Time.get_unix_time_from_system() - float(data.updated))
			)
			ready += 1
		else:
			update_badge(rows[slot].bk, "BK", "")
			rows[slot].logic.text = str(data.get("status", "waiting")).capitalize()
			rows[slot].logic.add_theme_font_size_override("font_size", 12)
			rows[slot].logic.modulate = Color("ffd479")
			rows[slot].logic.tooltip_text = data.get(
				"message", "Waiting for fresh Universal Tracker data"
			)
	status_label.text = "Universal Tracker: %d/%d reporting · ? = unverified" % [ready, rows.size()]
	refresh()


func update_badge(badge: Label, text: String, tooltip: String):
	# Apply only the final state. Do not hide, relabel, and show an unchanged
	# badge on every poll: this repeatedly invalidates text and card layout.
	if badge.text != text:
		badge.text = text
	if badge.tooltip_text != tooltip:
		badge.tooltip_text = tooltip
	var show_badge := not tooltip.is_empty()
	if badge.visible != show_badge:
		badge.visible = show_badge


func _exit_tree():
	if bridge_pid > 0 and OS.is_process_running(bridge_pid):
		var file := FileAccess.open(
			Save.data_path("tracker_status/stop-" + session_id), FileAccess.WRITE
		)
		if file:
			file.store_string("stop")
