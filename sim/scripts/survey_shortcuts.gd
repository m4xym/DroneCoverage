extends Node

const MIN_STEP := 1
const MAX_STEP := 8

# Each step represents 0.5× playback speed.
var speed_step := 2
var previous_time_scale := 1.0

@onready var panel = $Interface/PanelUI

var slower := Button.new()
var faster := Button.new()
var speed_label := Label.new()


func _ready() -> void:
	previous_time_scale = Engine.time_scale
	panel.dialog.add_to_group("survey_settings_panel")

	slower.text = "−"
	slower.tooltip_text = "Decrease simulation speed (−)"
	slower.pressed.connect(change_speed.bind(-1))
	panel.toolbar.add_child(slower)

	panel.toolbar.add_child(speed_label)

	faster.text = "+"
	faster.tooltip_text = "Increase simulation speed (+)"
	faster.pressed.connect(change_speed.bind(1))
	panel.toolbar.add_child(faster)

	panel.toolbar.visibility_changed.connect(sync_speed)
	sync_speed()


func change_speed(direction: int) -> void:
	speed_step = clampi(speed_step + direction, MIN_STEP, MAX_STEP)
	sync_speed()


func sync_speed() -> void:
	var multiplier := speed_step * 0.5
	speed_label.text = "%.1f×" % multiplier

	slower.disabled = speed_step == MIN_STEP
	faster.disabled = speed_step == MAX_STEP

	if panel.toolbar.is_visible_in_tree():
		Engine.time_scale = previous_time_scale * multiplier
	else:
		Engine.time_scale = previous_time_scale


func _exit_tree() -> void:
	Engine.time_scale = previous_time_scale


func _input(event: InputEvent) -> void:
	if not event is InputEventKey or not panel.toolbar.is_visible_in_tree():
		return

	if event.ctrl_pressed or event.alt_pressed or event.meta_pressed:
		return

	match event.keycode:
		KEY_SPACE:
			if event.pressed and not event.echo:
				panel.toggle_pause()

		KEY_PLUS, KEY_EQUAL, KEY_KP_ADD:
			if event.pressed and not event.echo:
				change_speed(1)

		KEY_MINUS, KEY_KP_SUBTRACT:
			if event.pressed and not event.echo:
				change_speed(-1)

		_:
			return

	get_viewport().set_input_as_handled()
