extends Node

@onready var root = get_tree().root

var scene: Node
var summary: Node


func _ready():
	call_deferred("run_check")


func finish(ok: bool, message: String):
	Save.save_file("validation.json", {"ok": ok, "message": message})
	print(("PASS: " if ok else "FAIL: ") + message)
	if is_instance_valid(scene):
		root.remove_child(scene)
		scene.queue_free()
	await get_tree().create_timer(4).timeout
	get_tree().quit(0 if ok else 1)


func run_check():
	scene = load("res://ItemFeed.tscn").instantiate()
	root.add_child(scene)
	await get_tree().process_frame
	await get_tree().process_frame
	summary = scene.get_node("BodyScroll/Content/GameSummary")
	if OS.get_environment("SUITE_SMOKE") != "live":
		var valid: bool = (
			Counter.settings.games.is_empty()
			and summary.get_child(0).visible
			and summary.bridge_pid == -1
		)
		await finish(
			valid, "Fresh download shows setup, uses an isolated profile, and starts no UT workers"
		)
		return
	var deadline := Time.get_ticks_msec() + 110000
	while Time.get_ticks_msec() < deadline:
		var verified := 0
		for slot in Counter.settings.games:
			var status: Dictionary = Save.load_file(
				(
					"tracker_status/"
					+ summary.session_id
					+ "/"
					+ str(slot).validate_filename()
					+ ".json"
				)
			)
			if (
				status.get("status", "") == "ok"
				and Time.get_unix_time_from_system() - float(status.get("updated", 0)) < 12
			):
				verified += 1
		if Counter.total_checks > 0 and verified == Counter.settings.games.size():
			if DisplayServer.get_name() != "headless":
				await RenderingServer.frame_post_draw
				root.get_texture().get_image().save_png(Save.data_path("live-preview.png"))
			await finish(
				true,
				"Room connection, check totals, and " + str(verified) + " live UT workers verified"
			)
			return
		await get_tree().create_timer(1).timeout
	await finish(false, "Timed out waiting for room totals and verified UT workers")
