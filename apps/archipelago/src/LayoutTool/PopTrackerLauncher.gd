extends AcceptDialog

var executable: LineEdit
var pack_select: OptionButton
var variant_select: OptionButton
var message: Label
var packs: Array[Dictionary] = []
var executable_picker: FileDialog


func _ready():
	title = "PopTracker"
	min_size = Vector2i(560, 320)
	unresizable = true
	get_ok_button().text = "Close"
	close_requested.connect(hide)
	canceled.connect(hide)
	confirmed.connect(hide)
	window_input.connect(
		func(event):
			if event.is_action_pressed("ui_cancel"):
				hide()
	)
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 10)
	add_child(box)
	var heading := Label.new()
	heading.text = "Choose a game and layout"
	heading.add_theme_font_size_override("font_size", 20)
	box.add_child(heading)
	var grid := GridContainer.new()
	grid.columns = 2
	grid.add_theme_constant_override("h_separation", 14)
	grid.add_theme_constant_override("v_separation", 10)
	box.add_child(grid)
	var game_label := Label.new()
	game_label.text = "Game"
	grid.add_child(game_label)
	pack_select = OptionButton.new()
	pack_select.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	pack_select.item_selected.connect(select_pack)
	grid.add_child(pack_select)
	var layout_label := Label.new()
	layout_label.text = "Layout"
	grid.add_child(layout_label)
	variant_select = OptionButton.new()
	variant_select.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	grid.add_child(variant_select)
	var label := Label.new()
	label.text = "PopTracker executable"
	label.add_theme_font_size_override("font_size", 12)
	box.add_child(label)
	var path_row := HBoxContainer.new()
	box.add_child(path_row)
	executable = LineEdit.new()
	executable.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	path_row.add_child(executable)
	var browse := Button.new()
	browse.text = "Browse…"
	browse.pressed.connect(browse_executable)
	path_row.add_child(browse)
	executable_picker = FileDialog.new()
	executable_picker.title = "Choose poptracker.exe"
	executable_picker.access = FileDialog.ACCESS_FILESYSTEM
	executable_picker.file_mode = FileDialog.FILE_MODE_OPEN_FILE
	executable_picker.filters = PackedStringArray(["*.exe ; Windows applications"])
	executable_picker.file_selected.connect(select_executable)
	add_child(executable_picker)
	var scan := Button.new()
	scan.text = "Rescan"
	scan.pressed.connect(scan_packs)
	path_row.add_child(scan)
	var launch := Button.new()
	launch.text = "Open game"
	launch.custom_minimum_size.y = 36
	launch.pressed.connect(launch_selected)
	box.add_child(launch)
	message = Label.new()
	message.custom_minimum_size = Vector2(520, 36)
	message.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	message.add_theme_font_size_override("font_size", 12)
	box.add_child(message)


func browse_executable():
	var folder := executable.text.strip_edges().get_base_dir()
	if DirAccess.dir_exists_absolute(folder):
		executable_picker.current_dir = folder
	executable_picker.popup_centered(Vector2i(760, 540))


func select_executable(path: String):
	if not FileAccess.file_exists(path) or path.get_extension().to_lower() != "exe":
		message.text = "Select an existing PopTracker executable."
		return
	executable.text = path
	save_executable()
	scan_packs()


func save_executable():
	var config := Save.load_file("APSettings.json")
	if config.get("poptracker", {}).get("executable_path", "") != executable.text.strip_edges():
		Save.save_file(
			"backups/poptracker-settings-" + str(Time.get_unix_time_from_system()) + ".json", config
		)
		config.poptracker = {"executable_path": executable.text.strip_edges()}
		Save.save_file("APSettings.json", config)


func show_launcher():
	executable.text = Save.load_file("APSettings.json").get("poptracker", {}).get(
		"executable_path", ""
	)
	scan_packs()
	popup_centered(Vector2i(580, 340))


func add_pack(manifest, path: String):
	if manifest is Dictionary and manifest.has("package_uid"):
		packs.append({"manifest": manifest, "path": path})


func scan_packs():
	packs.clear()
	pack_select.clear()
	variant_select.clear()
	if executable.text.strip_edges().is_empty():
		message.text = "Click Browse to select poptracker.exe. Its installed packs will appear automatically."
		return
	var folder := executable.text.strip_edges().get_base_dir().path_join("packs")
	var dir := DirAccess.open(folder)
	if dir == null:
		message.text = "No packs folder beside this executable. Select your poptracker.exe."
		return
	for entry in dir.get_directories():
		var path := folder.path_join(entry)
		var manifest_path := path.path_join("manifest.json")
		if FileAccess.file_exists(manifest_path):
			add_pack(read_manifest(FileAccess.get_file_as_string(manifest_path)), path)
	for entry in dir.get_files():
		if entry.get_extension().to_lower() != "zip":
			continue
		var zip := ZIPReader.new()
		var path := folder.path_join(entry)
		if zip.open(path) == OK:
			for file in zip.get_files():
				if file == "manifest.json" or file.ends_with("/manifest.json"):
					add_pack(read_manifest(zip.read_file(file).get_string_from_utf8()), path)
					break
			zip.close()
	packs.sort_custom(
		func(a, b):
			return (
				str(a.manifest.get("name", "")).naturalnocasecmp_to(str(b.manifest.get("name", "")))
				< 0
			)
	)
	for pack in packs:
		pack_select.add_item(
			(
				str(pack.manifest.get("name", pack.manifest.package_uid))
				+ " · "
				+ str(pack.manifest.get("package_version", ""))
			)
		)
	message.text = "Choose a pack and layout. Connect to your room using PopTracker's AP controls."
	if not packs.is_empty():
		select_pack(0)
	else:
		message.text = "No installed pack manifests found."


func select_pack(index: int):
	variant_select.clear()
	var variants: Dictionary = packs[index].manifest.get("variants", {})
	for key in variants:
		variant_select.add_item(str(variants[key].get("display_name", key)))
		variant_select.set_item_metadata(variant_select.item_count - 1, key)


func launch_selected() -> int:
	if pack_select.selected < 0 or not FileAccess.file_exists(executable.text.strip_edges()):
		message.text = "Select an existing executable and installed pack first."
		return -1
	var args := PackedStringArray(["--no-console"])
	if variant_select.selected >= 0:
		args.append_array(
			["--pack-variant", str(variant_select.get_item_metadata(variant_select.selected))]
		)
	args.append(packs[pack_select.selected].path)
	var pid := OS.create_process(executable.text.strip_edges(), args, false)
	if pid < 0:
		message.text = "PopTracker could not start. Check its executable path."
	else:
		save_executable()
		message.text = "Opened " + pack_select.get_item_text(pack_select.selected)
	return pid


func read_manifest(text: String):
	var parser := JSON.new()
	if parser.parse(text) == OK:
		return parser.data
	return null
