extends Control

const SURVEY := preload("res://scenes/SurveyFlight.tscn")

const GROUPS := {
	"Map": [
		"MapWidth", "MapHeight", "MapLayout", "MapSeed",
		"TreeCells", "IncludeLandscapeFeatures",
	],
	"Fleet": [
		"Strategy", "DroneCount", "VoronoiStarts",
		"FailedDroneNumbers", "FailureTick", "EnableRecovery",
	],
	"Flight and camera": ["SensorRadius", "FlightSpeed", "StartAngled"],
}

const LABELS := {
	"TreeCells": "Tree cells (x,y)",
	"VoronoiStarts": "Drone starts (x,y)",
	"FailedDroneNumbers": "Failures (drone@tick)",
	"FailureTick": "Default tick / random max",
	"FlightSpeed": "Speed (0 = scene timer)",
}

const COORDINATES := ["TreeCells", "VoronoiStarts"]

var fields := {}
var defaults := {}
var applied := {}
var applied_random_positions := false

var run: Node
var previous_mode := Node.PROCESS_MODE_INHERIT

var dialog := PanelContainer.new()
var toolbar := HFlowContainer.new()
var generated_positions := ""
var pause_button := Button.new()
var form := VBoxContainer.new()
var notice := Label.new()
var random_failure_count := LineEdit.new()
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

	defaults.FailureTicks = preset.FailureTicks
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
	toolbar.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_WIDE)
	toolbar.grow_horizontal = Control.GROW_DIRECTION_END
	toolbar.grow_vertical = Control.GROW_DIRECTION_BEGIN
	toolbar.offset_left = 12
	toolbar.offset_right = -12
	toolbar.offset_top = -12
	toolbar.offset_bottom = -12

	configure_button(toolbar, Button.new(), "Settings", open_settings)
	configure_button(toolbar, pause_button, "Pause", toggle_pause)
	configure_button(toolbar, Button.new(), "Restart", restart_run)
	toolbar.hide()

	write_form(defaults)
	for key in ["MapWidth", "MapHeight", "DroneCount"]:
		fields[key].value_changed.connect(invalidate_generated_positions)
	for key in ["MapLayout", "Strategy"]:
		fields[key].item_selected.connect(invalidate_generated_positions)
	fields.IncludeLandscapeFeatures.toggled.connect(invalidate_generated_positions)


func invalidate_generated_positions(_value: Variant) -> void:
	if generated_positions != "" and fields.VoronoiStarts.text == generated_positions:
		fields.VoronoiStarts.clear()
	generated_positions = ""


func randomize_positions() -> void:
	var preset := SURVEY.instantiate()
	preset.MapWidth = int(fields.MapWidth.value)
	preset.MapHeight = int(fields.MapHeight.value)
	preset.DroneCount = int(fields.DroneCount.value)
	preset.MapLayout = fields.MapLayout.get_selected_id()
	preset.Strategy = fields.Strategy.get_selected_id()
	preset.IncludeLandscapeFeatures = fields.IncludeLandscapeFeatures.button_pressed
	var error: String = preset.RandomizeStarts()
	if error.is_empty():
		generated_positions = format_coordinates(preset.VoronoiStarts)
		fields.VoronoiStarts.text = generated_positions
	notice.text = error
	preset.free()


func randomize_failures() -> void:
	var fleet_size := int(fields.DroneCount.value)
	# For a manually positioned tree walk or preview, the start list defines the fleet.
	var starts := String(fields.VoronoiStarts.text).strip_edges()
	if fields.Strategy.get_selected_id() >= 2 and not starts.is_empty():
		fleet_size = starts.split(";").size()
	var requested := random_failure_count.text.strip_edges()
	if not requested.is_empty() and (not requested.is_valid_int() or int(requested) < 0 or int(requested) > fleet_size):
		notice.text = "Choose a failure count between 0 and %d." % fleet_size
		return
	var count := randi_range(0, fleet_size) if requested.is_empty() else int(requested)
	var ids := range(1, fleet_size + 1)
	ids.shuffle()
	ids.resize(count)
	ids.sort()
	var pool := range(int(fields.FailureTick.value) + 1)
	var ticks := PackedInt32Array()
	for i in range(count):
		var slot := i % pool.size()
		if slot == 0:
			pool.shuffle()
		ticks.append(pool[slot])
	fields.FailedDroneNumbers.text = format_failures(ids, ticks)
	notice.text = ""


func format_failures(ids: PackedInt32Array, ticks: PackedInt32Array) -> String:
	var labels := PackedStringArray()
	for i in range(ids.size()):
		labels.append("%d@%d" % [ids[i], ticks[i]] if i < ticks.size() else str(ids[i]))
	return ", ".join(labels)


func format_coordinates(points: Array) -> String:
	var entries := PackedStringArray()
	for p: Vector2i in points:
		entries.append("%d,%d" % [p.x, p.y])
	return "; ".join(entries)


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

	if key == "FailedDroneNumbers":
		var line := LineEdit.new()
		line.placeholder_text = "1@5, 3@20, 4"
		line.tooltip_text = "Use drone@tick. A bare drone ID uses the default tick. Leave blank for no failures."
		editor = line

	elif key in COORDINATES:
		var line := LineEdit.new()
		line.placeholder_text = "Automatic (one per drone)" if key == "VoronoiStarts" else "0,0; 47,0; 0,29"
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
	if key == "VoronoiStarts":
		configure_button(form, Button.new(), "Randomize positions", randomize_positions)
	elif key == "FailedDroneNumbers":
		var choices := HBoxContainer.new()
		form.add_child(choices)
		random_failure_count.placeholder_text = "Count (blank = random)"
		random_failure_count.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		choices.add_child(random_failure_count)
		configure_button(choices, Button.new(), "Randomize failures", randomize_failures)


func write_form(values: Dictionary) -> void:
	generated_positions = ""
	for key in fields:
		var editor: Control = fields[key]
		var value: Variant = values[key]

		if editor is LineEdit:
			editor.text = format_failures(value, values.FailureTicks) if key == "FailedDroneNumbers" else format_coordinates(value)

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

		if key == "FailedDroneNumbers":
			var ids := PackedInt32Array()
			var ticks := PackedInt32Array()
			var explicit_ticks := false
			if not editor.text.strip_edges().is_empty():
				for entry: String in editor.text.split(","):
					var parts := entry.split("@")
					var id_text := parts[0].strip_edges()
					if not id_text.is_valid_int() or int(id_text) < 1 or int(id_text) > 64:
						notice.text = "Enter comma-separated drone IDs from 1 to 64, or leave the list blank."
						return {}
					var tick := int(fields.FailureTick.value)
					if parts.size() > 1:
						var tick_text := parts[1].strip_edges()
						if parts.size() != 2 or not tick_text.is_valid_int() or int(tick_text) < 0 or int(tick_text) > 2147483647:
							notice.text = "Use drone@tick with a nonnegative 32-bit tick."
							return {}
						tick = int(tick_text)
						explicit_ticks = true
					ids.append(int(id_text))
					ticks.append(tick)
			values.FailureTicks = ticks if explicit_ticks else PackedInt32Array()
			values[key] = ids

		elif editor is LineEdit:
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
		launch(values, values.VoronoiStarts.is_empty() or fields.VoronoiStarts.text == generated_positions)


func launch(values: Dictionary, random_positions: bool) -> void:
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
	applied_random_positions = random_positions
	applied = values.duplicate(true)
	applied.VoronoiStarts = next.VoronoiStarts.duplicate()
	pause_button.text = "Pause"

	var camera := run.get_node_or_null("Camera3D") as Camera3D
	if camera:
		camera.make_current()

	dialog.hide()
	toolbar.show()


func restart_run() -> void:
	if not applied.is_empty():
		launch(applied, applied_random_positions)


func open_settings() -> void:
	if not is_instance_valid(run):
		return

	previous_mode = run.process_mode
	run.process_mode = Node.PROCESS_MODE_DISABLED

	write_form(applied)
	if applied_random_positions:
		generated_positions = fields.VoronoiStarts.text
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
