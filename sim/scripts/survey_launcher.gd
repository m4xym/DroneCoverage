extends Control

const SURVEY := preload("res://scenes/SurveyFlight.tscn")

const GROUPS := {
	"Map": [
		"MapWidth", "MapHeight", "MapLayout", "MapSeed",
		"TreeCells", "IncludeLandscapeFeatures",
	],
	"Fleet": [
		"Strategy", "DroneCount", "VoronoiStarts",
		"FailedDroneNumber", "FailureTick", "EnableRecovery",
	],
	"Flight and camera": ["SensorRadius", "FlightSpeed", "StartAngled"],
}

const LABELS := {
	"TreeCells": "Tree cells (x,y)",
	"VoronoiStarts": "Drone starts (x,y)",
	"FailedDroneNumber": "Failed drone (0 = none)",
	"FlightSpeed": "Speed (0 = scene timer)",
}

const COORDINATES := ["TreeCells", "VoronoiStarts"]

var fields := {}
var defaults := {}
var applied := {}

var run: Node
var previous_mode := Node.PROCESS_MODE_INHERIT

var dialog := PanelContainer.new()
var toolbar := HBoxContainer.new()
var pause_button := Button.new()
var form := VBoxContainer.new()
var notice := Label.new()
var start_button := Button.new()
var resume_button := Button.new()


func _ready() -> void:
	# A detached instance exposes the saved settings without starting a flight.
	var preset := SURVEY.instantiate()
	var metadata := {}

	for item in preset.get_property_list():
		metadata[String(item.name)] = item

	add_child(dialog)
	dialog.set_anchors_and_offsets_preset(Control.PRESET_LEFT_WIDE)
	resized.connect(fit_panel)
	fit_panel()

	var margin := MarginContainer.new()
	for side in ["left", "right", "top", "bottom"]:
		margin.add_theme_constant_override("margin_" + side, 16)
	dialog.add_child(margin)

	var scroll := ScrollContainer.new()
	margin.add_child(scroll)
	form.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(form)

	heading("Survey setup", 24)

	for group in GROUPS:
		heading(group, 18)

		for key in GROUPS[group]:
			if not metadata.has(key):
				notice.text = "Missing survey setting: " + key + ". Build the C# project first."
				form.add_child(notice)
				preset.free()
				return

			defaults[key] = preset.get(key)
			add_field(key, metadata[key])

	preset.free()

	form.add_child(notice)
	notice.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	notice.modulate = Color("#ffca80")

	var actions := HFlowContainer.new()
	form.add_child(actions)
	configure_button(actions, start_button, "Start survey", apply_form)
	configure_button(actions, resume_button, "Resume current run", resume_run)
	configure_button(actions, Button.new(), "Restore scene defaults", restore_defaults)
	resume_button.hide()

	add_child(toolbar)
	toolbar.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT)
	toolbar.grow_horizontal = Control.GROW_DIRECTION_END
	toolbar.grow_vertical = Control.GROW_DIRECTION_BEGIN
	toolbar.offset_left = 12
	toolbar.offset_right = 12
	toolbar.offset_top = -12
	toolbar.offset_bottom = -12

	configure_button(toolbar, Button.new(), "Settings", open_settings)
	configure_button(toolbar, pause_button, "Pause", toggle_pause)
	configure_button(toolbar, Button.new(), "Restart", restart_run)
	toolbar.hide()

	write_form(defaults)


func fit_panel() -> void:
	dialog.offset_right = minf(440.0, size.x)


func toggle_pause() -> void:
	if not is_instance_valid(run):
		return
	if run.process_mode == Node.PROCESS_MODE_DISABLED:
		run.process_mode = Node.PROCESS_MODE_INHERIT
		pause_button.text = "Pause"
	else:
		run.process_mode = Node.PROCESS_MODE_DISABLED
		pause_button.text = "Resume"


func heading(title: String, size: int) -> void:
	var label := Label.new()
	label.text = title
	label.add_theme_font_size_override("font_size", size)
	form.add_child(label)


func configure_button(
	parent: Control,
	button: Button,
	title: String,
	action: Callable
) -> void:
	button.text = title
	button.pressed.connect(action)
	parent.add_child(button)


func add_field(key: String, info: Dictionary) -> void:
	var row := HBoxContainer.new()
	form.add_child(row)

	var label := Label.new()
	label.text = LABELS.get(key, key.capitalize())
	label.custom_minimum_size.x = 170
	row.add_child(label)

	var editor: Control

	if key in COORDINATES:
		var line := LineEdit.new()
		line.placeholder_text = "0,0; 47,0; 0,29"
		line.tooltip_text = "Separate coordinate pairs with a semicolon."
		editor = line

	elif info.type == TYPE_BOOL:
		editor = CheckBox.new()

	elif info.hint == PROPERTY_HINT_ENUM:
		var menu := OptionButton.new()
		var next_id := 0

		for entry in String(info.hint_string).split(","):
			var parts := entry.split(":", true, 1)
			if parts.size() == 2:
				next_id = int(parts[1])

			menu.add_item(parts[0].strip_edges().capitalize(), next_id)
			next_id += 1

		editor = menu

	else:
		var spin := SpinBox.new()
		spin.min_value = -2147483648
		spin.max_value = 2147483647
		spin.step = 1 if info.type == TYPE_INT else 0.1

		if info.hint == PROPERTY_HINT_RANGE:
			var parts := String(info.hint_string).split(",")
			spin.min_value = float(parts[0])
			spin.max_value = float(parts[1])

			if parts.size() > 2 and parts[2].is_valid_float():
				spin.step = float(parts[2])

		spin.update_on_text_changed = true
		editor = spin

	editor.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	row.add_child(editor)
	fields[key] = editor


func write_form(values: Dictionary) -> void:
	for key in fields:
		var editor: Control = fields[key]
		var value: Variant = values[key]

		if editor is LineEdit:
			var entries := PackedStringArray()
			for p: Vector2i in value:
				entries.append("%d,%d" % [p.x, p.y])
			editor.text = "; ".join(entries)

		elif editor is CheckBox:
			editor.button_pressed = value

		elif editor is OptionButton:
			editor.select(editor.get_item_index(value))

		elif editor is SpinBox:
			editor.value = value


func read_form() -> Dictionary:
	var values := {}

	for key in fields:
		var editor: Control = fields[key]

		if editor is LineEdit:
			var points: Array[Vector2i] = []

			if not editor.text.strip_edges().is_empty():
				for entry: String in editor.text.split(";"):
					var xy := entry.split(",")

					if (
						xy.size() != 2
						or not xy[0].strip_edges().is_valid_int()
						or not xy[1].strip_edges().is_valid_int()
					):
						notice.text = "%s contains an invalid pair. Example: 0,0; 12,4" % LABELS[key]
						return {}

					points.append(Vector2i(
						int(xy[0].strip_edges()),
						int(xy[1].strip_edges())
					))

			values[key] = points

		elif editor is CheckBox:
			values[key] = editor.button_pressed

		elif editor is OptionButton:
			values[key] = editor.get_selected_id()

		elif editor is SpinBox:
			if typeof(defaults[key]) == TYPE_INT:
				values[key] = roundi(editor.value)
			else:
				values[key] = editor.value

	return values


func restore_defaults() -> void:
	write_form(defaults)
	notice.text = "Scene defaults loaded into the form."


func apply_form() -> void:
	notice.text = ""
	var values := read_form()

	if not values.is_empty():
		launch(values)


func launch(values: Dictionary) -> void:
	var next := SURVEY.instantiate()
	for key in values:
		next.set(key, values[key])

	var host := get_parent().get_parent()
	host.add_child(next)

	# SurveyFlight reports initialization errors on its inherited Progress label.
	var progress := next.get_node_or_null("Progress") as Label
	if progress != null and progress.text.begins_with("Cannot start"):
		notice.text = progress.text
		host.remove_child(next)
		next.queue_free()

		if is_instance_valid(run):
			var old_camera := run.get_node_or_null("Camera3D") as Camera3D
			if old_camera:
				old_camera.make_current()
		return

	if is_instance_valid(run):
		run.get_parent().remove_child(run)
		run.queue_free()

	run = next
	applied = values.duplicate(true)
	pause_button.text = "Pause"

	var camera := run.get_node_or_null("Camera3D") as Camera3D
	if camera:
		camera.make_current()

	dialog.hide()
	toolbar.show()


func restart_run() -> void:
	if not applied.is_empty():
		launch(applied)


func open_settings() -> void:
	if not is_instance_valid(run):
		return

	previous_mode = run.process_mode
	run.process_mode = Node.PROCESS_MODE_DISABLED

	write_form(applied)
	notice.text = ""
	start_button.text = "Apply and restart"
	resume_button.text = "Back to paused run" if previous_mode == Node.PROCESS_MODE_DISABLED else "Resume current run"
	resume_button.show()
	toolbar.hide()
	dialog.show()


func resume_run() -> void:
	run.process_mode = previous_mode
	dialog.hide()
	toolbar.show()
