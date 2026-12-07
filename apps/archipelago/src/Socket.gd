class_name Socket
extends Node

const MAXIMUM_PACKET_SIZE := 32 * 1024 * 1024
const CONNECTION_COMMAND := (
	'[{"cmd":"Connect","password":"{password}","game":"{game}",'
	+ '"name":"{slot}","uuid":"{uuid}","version":{version},'
	+ '"items_handling":{items_handling},'
	+ '"tags":["AP","Tracker","DeathLink","TextOnly"],"slot_data":true}]'
)

signal updates_received(updates: Array[Update])
signal inventory_received(slot: String, packet: Dictionary)
signal locations_received(slot: String, packet: Dictionary)
signal status_received(slot: String, completed: bool)
var inventory_sockets := {}
var connections := {}
var watch_connection := {}

var socket = WebSocketPeer.new()
var url := ""
var password := ""
var room_info := {}
var pending_packets := []


func _init(url: String, password: String) -> void:
	self.url = url
	self.password = password


func _ready():
	socket.inbound_buffer_size = MAXIMUM_PACKET_SIZE
	set_process(false)


func fetch_room_info():
	var err = socket.connect_to_url(url)
	if err == OK:
		print("Connecting to %s..." % url)
	else:
		push_error("Unable to connect.")
		return

	var packet = await await_packet(socket)
	room_info = packet[0]


func close():
	socket.close()
	queue_free()


func await_packet(socket: WebSocketPeer):
	while true:
		socket.poll()
		var state := socket.get_ready_state()

		if state == WebSocketPeer.STATE_OPEN:
			while socket.get_available_packet_count():
				var packet = socket.get_packet()
				if socket.was_string_packet():
					var packet_text = packet.get_string_from_utf8()
					return JSON.parse_string(packet_text)
				else:
					print("Received binary data")

		elif state == WebSocketPeer.STATE_CLOSED:
			var code = socket.get_close_code()
			var reason = socket.get_close_reason()
			print(
				"WebSocket closed with code: %d, reason %s. Clean: %s" % [code, reason, code != -1]
			)

		await get_tree().physics_frame


func await_cmd_packet(socket: WebSocketPeer, cmd: String):
	while true:
		var packet_pack = await await_packet(socket)
		if packet_pack == null:
			continue
		for packet in packet_pack:
			if packet["cmd"] == cmd:
				return packet


func fetch_data_package(game):
	socket.send_text('[{"cmd":"GetDataPackage","games":["' + game + '"]}]')

	var data_package = await await_cmd_packet(socket, "DataPackage")
	return data_package["data"]["games"][game]


func fetch_inventory(game: String, slot: String, uuid: String) -> Game_Inventory:
	var inventory := Game_Inventory.new()
	var game_socket := WebSocketPeer.new()
	game_socket.inbound_buffer_size = MAXIMUM_PACKET_SIZE
	var err = game_socket.connect_to_url(url)

	if err != OK:
		push_error("Unable to connect.")
		return

	await await_cmd_packet(game_socket, "RoomInfo")

	var command := CONNECTION_COMMAND.format(
		{
			"password": password,
			"game": game,
			"slot": slot,
			"uuid": uuid + "-counter-" + str(OS.get_process_id()) + "-" + slot,
			"items_handling": "7",
			"version": JSON.stringify(Counter.settings.archipelago_connection_data.version)
		}
	)
	game_socket.send_text(command)

	while inventory.connected_packet.is_empty():
		var packet_pack = await await_packet(game_socket)
		if packet_pack == null:
			continue
		for packet in packet_pack:
			match packet["cmd"]:
				"Connected":
					inventory.connected_packet = packet
				"ReceivedItems":
					inventory.received_items_packet = packet
				"ConnectionRefused":
					push_error(
						"Connection refused for " + slot + ": " + str(packet.get("errors", []))
					)
					game_socket.close()
					return inventory
	inventory_sockets[slot] = game_socket
	connections[slot] = {
		"command": command, "last": Time.get_ticks_msec(), "sync": Time.get_ticks_msec(), "retry": 0
	}
	var status_key := (
		"_read_client_status_%d_%d"
		% [int(inventory.connected_packet.get("team", 0)), int(inventory.connected_packet["slot"])]
	)
	game_socket.send_text(
		JSON.stringify(
			[{"cmd": "Get", "keys": [status_key]}, {"cmd": "SetNotify", "keys": [status_key]}]
		)
	)

	return inventory


func watch_for_updates(game: String, slot: String, uuid: String):
	var command := JSON.stringify(
		[
			{
				"cmd": "Connect",
				"password": password,
				"game": game,
				"name": slot,
				"uuid": uuid + "-feed-" + str(OS.get_process_id()),
				"version": Counter.settings.archipelago_connection_data.version,
				"items_handling": 0,
				"tags": ["AP", "Tracker", "TextOnly"],
				"slot_data": false
			}
		]
	)
	watch_connection = {
		"command": command, "last": Time.get_ticks_msec(), "sync": Time.get_ticks_msec(), "retry": 0
	}
	socket.send_text(command)
	set_process(true)


func poll_connection(peer: WebSocketPeer, info: Dictionary) -> Array:
	peer.poll()
	var now := Time.get_ticks_msec()
	var packets := []
	if peer.get_ready_state() == WebSocketPeer.STATE_CLOSED:
		if now >= int(info.retry):
			info.retry = now + 5000
			peer.connect_to_url(url)
			info.last = now
		return packets
	while peer.get_available_packet_count() > 0:
		var batch = JSON.parse_string(peer.get_packet().get_string_from_utf8())
		info.last = now
		if not batch is Array:
			continue
		for packet in batch:
			if packet.get("cmd") == "RoomInfo":
				peer.send_text(info.command)
			else:
				packets.append(packet)
	if peer.get_ready_state() == WebSocketPeer.STATE_OPEN:
		if now - int(info.sync) > 15000:
			peer.send_text('[{"cmd":"Sync"},{"cmd":"Get","keys":[]}]')
			info.sync = now
		if now - int(info.last) > 45000:
			peer.close()
	return packets


func _process(_delta: float) -> void:
	for slot in inventory_sockets:
		var peer: WebSocketPeer = inventory_sockets[slot]
		for packet in poll_connection(peer, connections[slot]):
			match packet.get("cmd"):
				"ReceivedItems":
					inventory_received.emit(slot, packet)
				"Connected", "RoomUpdate":
					locations_received.emit(slot, packet)
				"Retrieved":
					for key in packet.get("keys", {}):
						if key.begins_with("_read_client_status_"):
							status_received.emit(slot, int(packet["keys"][key]) == 30)
				"SetReply":
					if str(packet.get("key", "")).begins_with("_read_client_status_"):
						status_received.emit(slot, int(packet.get("value", 0)) == 30)
	var updates: Array[Update] = []
	for packet in poll_connection(socket, watch_connection):
		var received: Update
		if packet.get("cmd") == "PrintJSON":
			received = print_json_update(packet)
		elif packet.get("cmd") == "Bounced":
			received = bounced_update(packet)
		if received != null:
			updates.append(received)
	if not updates.is_empty():
		updates_received.emit(updates)


func print_json_update(packet) -> Update:
	if not packet.has("type"):
		return null

	match packet["type"]:
		"Join":
			if packet["data"][0]["text"].contains("playing"):
				var update := Update_Player.new()
				update.update_type = Update_Player.Player_Update_Type.Join
				update.slot = int(packet["slot"])
				return update

		"Part":
			if packet["data"][0]["text"].contains("left"):
				var update := Update_Player.new()
				update.update_type = Update_Player.Player_Update_Type.Part
				update.slot = int(packet["slot"])
				return update

		"ItemSend":
			var update := Update_Item.new()
			update.item_id = int(packet["item"]["item"])
			update.location_id = int(packet["item"]["location"])
			update.receiving_player_id = int(packet["receiving"])
			update.sending_player_id = int(packet["item"]["player"])
			update.flags = int(packet["item"]["flags"])

			return update

		"Goal":
			var update := Update_Goal.new()
			update.slot = int(packet["slot"])
			return update

		"Collect":
			var update := Update_Collect.new()
			update.slot = int(packet["slot"])
			return update

		"Release":
			var update := Update_Release.new()
			update.slot = int(packet["slot"])
			return update

	return null


func bounced_update(packet) -> Update:
	if "DeathLink" in packet.get("tags", []):
		var update := Update_DeathLink.new()
		update.slot = Counter.get_slot_id_from_name(packet["data"]["source"])
		return update

	return null


class Game_Inventory:
	var connected_packet: Dictionary
	var received_items_packet: Dictionary


class Update:
	pass


class Update_Player:
	extends Update
	enum Player_Update_Type { Join, Part }
	var update_type: Player_Update_Type
	var slot: int


class Update_Item:
	extends Update
	var item_id: int
	var location_id: int
	var receiving_player_id: int
	var sending_player_id: int
	var flags: int


class Update_Goal:
	extends Update
	var slot: int


class Update_Collect:
	extends Update
	var slot: int


class Update_Release:
	extends Update
	var slot: int


class Update_DeathLink:
	extends Update
	var slot: int
