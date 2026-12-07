extends VBoxContainer

var rows := {}
var selected_slot := ""


func _ready():
	add_theme_constant_override("separation", 3)
	var console = load("res://LayoutTool/RoomConsole.gd").new()
	add_child(console)
	var summary = get_parent().get_node("GameSummary")

	var game_list := VBoxContainer.new()
	game_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	add_child(game_list)
	for slot in Counter.settings.games:
		var color: Color = Counter.get_color_for_slot(slot)
		var game: String = Counter.settings.games[slot]
		var title: String = summary.short_names.get(game, game) + " in-logic"
		var button := Button.new()
		button.alignment = HORIZONTAL_ALIGNMENT_LEFT
		button.custom_minimum_size.y = 30
		button.text = "▸ " + title + "  ·  …"
		button.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
		button.tooltip_text = slot + " · Click to show reachable, unchecked locations"
		button.add_theme_font_size_override("font_size", 14)
		for state in ["normal", "hover", "pressed", "focus"]:
			var style := StyleBoxFlat.new()
			style.bg_color = color.darkened(0.81 if state == "normal" else 0.66)
			style.border_color = color.darkened(0.4)
			style.set_border_width_all(1)
			style.border_width_left = 4
			style.set_corner_radius_all(4)
			style.content_margin_left = 10
			style.content_margin_right = 10
			button.add_theme_stylebox_override(state, style)
		for state in ["font_color", "font_hover_color", "font_pressed_color", "font_focus_color"]:
			button.add_theme_color_override(state, color)
		game_list.add_child(button)
		var names := RichTextLabel.new()
		names.custom_minimum_size.y = 160
		names.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		names.add_theme_font_size_override("normal_font_size", 14)
		names.selection_enabled = true
		names.bbcode_enabled = false
		names.text = "Connecting to Universal Tracker…"
		names.visible = false
		game_list.add_child(names)
		rows[slot] = {
			"button": button,
			"names": names,
			"title": title,
			"count": "…",
			"data": {},
			"available": false
		}
		button.pressed.connect(toggle_slot.bind(slot))
	summary.logic_updated.connect(update_locations)


func toggle_slot(slot: String):
	selected_slot = "" if selected_slot == slot else slot
	for key in rows:
		rows[key].names.visible = key == selected_slot
		update_title(key)


func update_title(slot: String):
	var row: Dictionary = rows[slot]
	row.button.text = (
		("▾ " if slot == selected_slot else "▸ ")
		+ row.title
		+ "  ·  "
		+ row.count
		+ " reachable"
		+ "  ·  "
		+ Counter.check_progress(slot)
	)


func update_locations(slot: String, data: Dictionary, available: bool):
	if not rows.has(slot):
		return
	var row: Dictionary = rows[slot]
	row.data = data
	row.available = available
	var next_text := ""
	var entrance_text := ""
	if available and data.has("locations"):
		var locations: Array = data.locations
		row.count = str(locations.size())
		next_text = (
			"\n".join(PackedStringArray(locations))
			if not locations.is_empty()
			else "No reachable, unchecked locations."
		)
		if data.get("entrance_status", "") == "ok":
			var entrances: Array = data.get("entrances", [])
			entrance_text = "AVAILABLE ENTRANCES · %d unexplored\n" % entrances.size()
			entrance_text += (
				"\n".join(PackedStringArray(entrances))
				if not entrances.is_empty()
				else "No reachable, unexplored entrances."
			)
			entrance_text += "\n\n"
		elif data.has("entrance_message"):
			next_text = str(data.entrance_message) + "\n\n" + next_text
		var details: Array = data.get("details", [])
		if not details.is_empty():
			next_text += "\n\n" + "\n".join(PackedStringArray(details))
	else:
		row.count = str(data.get("status", "waiting"))
		next_text = data.get("message", "Waiting for fresh Universal Tracker data…")
	if row.get("rendered_text", "") != entrance_text + next_text:
		row.rendered_text = entrance_text + next_text
		row.names.clear()
		if not entrance_text.is_empty():
			row.names.push_color(Color("b8ef86"))
			row.names.add_text(entrance_text)
			row.names.pop()
		row.names.add_text(next_text)
	update_title(slot)
