extends Node


func _ready():
	if "--self-test" in OS.get_cmdline_user_args():
		add_child(load("res://Smoke.gd").new())
	else:
		get_tree().change_scene_to_file.call_deferred("res://ItemFeed.tscn")
