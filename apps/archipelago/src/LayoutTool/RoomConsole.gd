extends VBoxContainer

const SESSION_FILE := "user://room-console-session.cfg"
var command: LineEdit
var send_button: Button
var output: RichTextLabel
var setup: AcceptDialog
var room_field: LineEdit
var session_field: LineEdit
var setup_message: Label
var request: HTTPRequest
var room_url := ""
var owner_session := ""
var log_url := ""
var state := "idle"
var verified := false
var log_offset := 0
var poll_timer: Timer


func _ready():
	add_theme_constant_override("separation", 3)
	var row := HBoxContainer.new()
	add_child(row)
	command = LineEdit.new()
	command.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	command.placeholder_text = "Server command · /help lists commands"
	command.text_submitted.connect(submit_command)
	row.add_child(command)
	send_button = Button.new()
	send_button.text = "Send"
	send_button.pressed.connect(func(): submit_command(command.text))
	row.add_child(send_button)
	var settings := Button.new()
	settings.text = "Room…"
	settings.pressed.connect(show_setup)
	row.add_child(settings)
	output = RichTextLabel.new()
	output.custom_minimum_size.y = 110
	output.bbcode_enabled = false
	output.selection_enabled = true
	output.scroll_following = true
	output.visible = false
	add_child(output)
	request = HTTPRequest.new()
	request.timeout = 15
	request.max_redirects = 0
	request.body_size_limit = 4 * 1024 * 1024
	request.request_completed.connect(receive_response)
	add_child(request)
	build_setup()
	room_url = str(Save.load_file("APSettings.json").get("room_console_url", ""))
	var saved := ConfigFile.new()
	if saved.load(SESSION_FILE) == OK:
		owner_session = str(saved.get_value("archipelago.gg", "session", ""))
	poll_timer = Timer.new()
	poll_timer.wait_time = 3
	poll_timer.timeout.connect(
		func():
			if verified and state == "idle":
				fetch_log()
	)
	add_child(poll_timer)
	poll_timer.start()


func build_setup():
	setup = AcceptDialog.new()
	setup.title = "Room console connection"
	setup.min_size = Vector2i(580, 350)
	setup.get_ok_button().text = "Close"
	setup.close_requested.connect(setup.hide)
	setup.confirmed.connect(setup.hide)
	setup.canceled.connect(setup.hide)
	add_child(setup)
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 8)
	setup.add_child(box)
	var label := Label.new()
	label.text = "Room webpage URL (change this for each new room)"
	box.add_child(label)
	room_field = LineEdit.new()
	room_field.placeholder_text = "https://archipelago.gg/room/…"
	box.add_child(room_field)
	var session_label := Label.new()
	session_label.text = "Room owner's browser session cookie"
	box.add_child(session_label)
	session_field = LineEdit.new()
	session_field.secret = true
	session_field.placeholder_text = "Paste the value of the archipelago.gg session cookie"
	box.add_child(session_field)
	var help := Label.new()
	help.custom_minimum_size = Vector2(550, 65)
	help.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	help.text = (
		"In the browser that owns this room: F12 → Application (or Storage) → Cookies → "
		+ "https://archipelago.gg → session. Copy its Value here. "
		+ "This authenticates the same owner console; it is not the room password. "
		+ "Stored locally, outside project files."
	)
	box.add_child(help)
	var connect_button := Button.new()
	connect_button.text = "Save and connect"
	connect_button.pressed.connect(save_connection)
	box.add_child(connect_button)
	setup_message = Label.new()
	setup_message.custom_minimum_size = Vector2(550, 36)
	setup_message.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(setup_message)


func show_setup():
	room_field.text = room_url
	session_field.text = owner_session
	setup_message.text = "Only the room owner can use server-console commands."
	setup.popup_centered(Vector2i(610, 370))


func valid_room_url(value: String) -> bool:
	var regex := RegEx.new()
	regex.compile("^https://archipelago\\.gg/room/[A-Za-z0-9_-]{22}/?$")
	return regex.search(value) != null


func save_connection():
	var next_url := room_field.text.strip_edges().trim_suffix("/")
	var cookie := session_field.text.strip_edges().trim_prefix("session=")
	if not valid_room_url(next_url):
		setup_message.text = "Enter an https://archipelago.gg/room/… URL."
		return
	if cookie.is_empty() or cookie.contains("\n") or cookie.contains("\r") or cookie.contains(";"):
		setup_message.text = "Paste only the session cookie value."
		return
	request.cancel_request()
	state = "idle"
	verified = false
	log_offset = 0
	log_url = ""
	output.clear()
	room_url = next_url
	owner_session = cookie
	var config := Save.load_file("APSettings.json")
	if config.get("room_console_url", "") != room_url:
		Save.save_file(
			"backups/room-console-" + str(Time.get_unix_time_from_system()) + ".json", config
		)
		config.room_console_url = room_url
		Save.save_file("APSettings.json", config)
	var saved := ConfigFile.new()
	saved.set_value("archipelago.gg", "session", owner_session)
	if saved.save(SESSION_FILE) != OK:
		setup_message.text = "Could not save the owner session locally."
		return
	setup_message.text = "Checking owner access…"
	verify_connection()


func append_output(text: String):
	output.show()
	output.add_text(text + "\n")

	if output.get_total_character_count() > 80000:
		output.text = output.get_parsed_text().right(60000)


func begin_request(
	url: String,
	purpose: String,
	method := HTTPClient.METHOD_GET,
	body := "",
	extra := PackedStringArray()
):
	state = purpose
	send_button.disabled = true
	var headers := PackedStringArray(["Cookie: session=" + owner_session])
	headers.append_array(extra)
	var error := request.request(url, headers, method, body)
	if error != OK:
		state = "idle"
		send_button.disabled = false
		append_output("Could not start room request. Your command was not sent.")


func verify_connection():
	if room_url.is_empty() or owner_session.is_empty():
		show_setup()
		return
	begin_request(room_url, "verify")


func submit_command(text: String):
	text = text.strip_edges()
	if text.is_empty() or state != "idle":
		return
	if not verified:
		append_output(
			"Connect the room console first. The command remains in the field; press Send after connecting."
		)
		verify_connection()
		return
	if not text.begins_with("/"):
		append_output("Server commands start with /. Use /help for this room's commands.")
		return

	begin_request(
		room_url,
		"command",
		HTTPClient.METHOD_POST,
		"cmd=" + text.uri_encode(),
		PackedStringArray(["Content-Type: application/x-www-form-urlencoded"])
	)


func fetch_log():
	if not log_url.is_empty():
		begin_request(
			log_url,
			"log",
			HTTPClient.METHOD_GET,
			"",
			PackedStringArray(["Range: bytes=%d-" % log_offset])
		)


func receive_response(result: int, code: int, _headers: PackedStringArray, body: PackedByteArray):
	var completed := state
	state = "idle"
	send_button.disabled = false
	if result != HTTPRequest.RESULT_SUCCESS:
		append_output(
			(
				"Room request failed. "
				+ (
					"Command delivery is uncertain; check the room log before retrying."
					if completed == "command"
					else "Check your connection and Room settings."
				)
			)
		)
		return
	var text := body.get_string_from_utf8()
	if completed == "verify":
		verified = false
		if code != 200 or not text.contains('id="command-form"'):
			setup_message.text = "Owner access not available. Check the URL and the session cookie from the browser that owns this room."
			append_output(setup_message.text)
			return
		var address: String = Counter.settings.archipelago_connection_data.url
		address = address.trim_prefix("wss://").trim_prefix("ws://").trim_suffix("/")
		if not text.contains("/connect " + address):
			setup_message.text = "This room does not match the counter's server. Update Settings or choose the matching room URL."
			append_output(setup_message.text)
			return
		var regex := RegEx.new()
		regex.compile('href="(/log/[A-Za-z0-9_-]+)"')
		var found := regex.search(text)
		if found == null:
			append_output("The room's log link was not found; console is not connected.")
			return
		log_url = "https://archipelago.gg" + found.get_string(1)
		verified = true
		setup.hide()
		append_output("Room console connected. /help lists server commands.")
		fetch_log()
	elif completed == "command":
		if code in [200, 302, 303]:
			append_output(
				"Submitted. Server replies appear below; submission does not confirm command success."
			)
			command.clear()
			fetch_log()
		else:
			verified = false
			append_output("Command request rejected (HTTP %d). Reconnect using Room…." % code)
	elif completed == "log":
		if code == 416:
			return
		if code not in [200, 206] or text.to_lower().contains("<!doctype html"):
			verified = false
			append_output("Cannot read the room log. Reconnect using Room….")
			return
		if code == 200:
			log_offset = body.size()
			if not text.is_empty():
				output.text = text.right(60000)
		else:
			log_offset += body.size()
			if not text.is_empty():
				append_output(text)
