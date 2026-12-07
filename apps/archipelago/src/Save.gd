class_name Save
extends Resource

static var room_filename := ""


static func app_path(file_name: String = "") -> String:
	var base := (
		ProjectSettings.globalize_path("res://")
		if OS.has_feature("editor")
		else OS.get_executable_path().get_base_dir()
	)
	return base.path_join(file_name)


static func data_path(file_name: String = "") -> String:
	var base := OS.get_environment("TRACKER_SUITE_DATA")
	if base.is_empty():
		base = (
			app_path("user-data")
			if FileAccess.file_exists(app_path("portable.flag"))
			else OS.get_environment("APPDATA").path_join("ArchipelagoTrackerSuite")
		)
	base = base.path_join("archipelago")
	DirAccess.make_dir_recursive_absolute(base)
	return base.path_join(file_name)


static func select_room(address: String, seed_name: String, slots: Array) -> void:
	var sorted_slots := slots.duplicate()
	sorted_slots.sort()
	var identity := JSON.stringify(
		[address.strip_edges().trim_suffix("/"), seed_name, sorted_slots]
	)
	room_filename = "room_logs/" + identity.sha256_text() + ".json"


var timer := 0.0
var log: Array[LogMessage] = []
var version: String = ProjectSettings.get_setting("application/config/version")
var starting_time := 0.0
var game_timer := {}
var notes := {}


static func save_file(file_name: String, data: Dictionary) -> void:
	var path := data_path(file_name)
	DirAccess.make_dir_recursive_absolute(path.get_base_dir())
	var file := FileAccess.open(path, FileAccess.WRITE)
	if file:
		file.store_string(JSON.stringify(data, "", false))
		file.close()


static func load_file(file_name: String) -> Dictionary:
	var path := data_path(file_name)
	if not FileAccess.file_exists(path):
		if file_name == "APSettings.json":
			var defaults: Dictionary = JSON.parse_string(
				FileAccess.get_file_as_string("res://APSettings.defaults.json")
			)
			save_file(file_name, defaults)
			return defaults
		return {}
	var file := FileAccess.open(path, FileAccess.READ)
	if file:
		var data = JSON.parse_string(file.get_as_text())
		file.close()
		return data

	return {}


static func load() -> Save:
	if room_filename.is_empty():
		return Save.new()
	var save_data := load_file(room_filename)
	if save_data == {}:
		return Save.new()

	var save := Save.new()
	save.timer = save_data.get("timer", 0.0)
	save.starting_time = save_data.get("starting_time", Time.get_unix_time_from_system())
	save.version = save_data.get(
		"generated_version", ProjectSettings.get("application/config/version")
	)
	save.game_timer = save_data.get("game_timer", {})
	save.notes = save_data.get("notes", {})

	var log_data: Array = save_data.get("log", [])
	for log_entry in log_data:
		if log_entry == null:
			continue
		save.log.append(LogMessage.from_json(log_entry))

	return save


func save():
	if room_filename.is_empty():
		return
	var log_data := []
	for log_message in log:
		log_data.append(log_message.to_json())

	var save_data := {
		"timer": timer,
		"log": log_data,
		"starting_time": starting_time,
		"generated_version": version,
		"game_timer": game_timer,
		"notes": notes
	}

	save_file(room_filename, save_data)
