extends Node

var changes := 0

func _ready():
	call_deferred("run_checks")

func run_checks():
	var summary = load("res://LayoutTool/GameSummary.gd").new()
	summary.status_label = Label.new()
	var badge := Label.new()
	badge.hide()
	add_child(badge)
	badge.visibility_changed.connect(func(): changes += 1)
	summary.rows = {"BadgeTest": {"bk": badge, "logic": Label.new()}}
	var data := {"session": summary.session_id, "updated": Time.get_unix_time_from_system(),
		"status": "ok", "count": 2, "bk_reason": "", "entrance_status": "ok",
		"entrance_count": 1, "entrances": ["Test entrance"]}
	var path: String = "tracker_status/" + summary.session_id + "/BadgeTest.json"
	Save.save_file(path, data)
	summary.refresh_logic()
	assert(badge.visible and badge.text == "!")
	assert(badge.tooltip_text.contains("Test entrance"))
	var initial_changes := changes
	for i in range(2000):
		summary.refresh_logic()
		if i % 100 == 0:
			await get_tree().process_frame
	assert(changes == initial_changes, "Unchanged badges must not hide/show on every poll")
	data.entrance_count = 0
	Save.save_file(path, data)
	summary.refresh_logic()
	assert(not badge.visible)
	data.count = 0
	data.bk_reason = "No reachable unchecked locations."
	Save.save_file(path, data)
	summary.refresh_logic()
	assert(badge.visible and badge.text == "BK")
	data.entrance_count = 1
	Save.save_file(path, data)
	summary.refresh_logic()
	assert(badge.visible and badge.text == "!")
	data.updated = 0
	Save.save_file(path, data)
	summary.refresh_logic()
	assert(not badge.visible)
	data.updated = Time.get_unix_time_from_system()
	data.status = "unverified"
	data.erase("count")
	Save.save_file(path, data)
	summary.refresh_logic()
	assert(not badge.visible and summary.rows.BadgeTest.logic.text == "Unverified")
	summary.rows.BadgeTest.logic.free()
	summary.status_label.free()
	summary.free()
	print("PASS: 2000 unchanged polls, !/BK transitions, zero zones, stale data, and unsupported UT")
	get_tree().quit()
