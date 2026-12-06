extends Node

@onready var camera := get_parent() as Camera3D


func _ready() -> void:
	camera.process_mode = Node.PROCESS_MODE_ALWAYS


func ground_at(pixel: Vector2) -> Vector3:
	var ray := camera.project_ray_normal(pixel)
	var origin := camera.project_ray_origin(pixel)
	return origin - ray * (origin.y / ray.y)


func _unhandled_input(event: InputEvent) -> void:
	if not camera.is_current():
		return

	var settings := get_tree().get_first_node_in_group("survey_settings_panel") as Control
	if settings != null and settings.is_visible_in_tree():
		return

	if event is InputEventMouseButton and event.pressed:
		var direction := 0

		match event.button_index:
			MOUSE_BUTTON_WHEEL_UP:
				direction = -1
			MOUSE_BUTTON_WHEEL_DOWN:
				direction = 1
			_:
				return

		var anchor := ground_at(event.position)
		var steps: float = event.factor if event.factor > 0.0 else 1.0
		camera.size = clampf(camera.size * pow(1.15, direction * steps), 6.0, 4096.0)
		camera.global_position += anchor - ground_at(event.position)

	elif event is InputEventMouseMotion and (event.button_mask & MOUSE_BUTTON_MASK_MIDDLE) != 0:
		var previous := ground_at(event.position - event.relative)
		camera.global_position += previous - ground_at(event.position)

	else:
		return

	get_viewport().set_input_as_handled()
