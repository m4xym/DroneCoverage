shader_type spatial;
render_mode unshaded;

uniform int sensor_count = 0;
uniform vec2 sensor_positions[64];
uniform vec4 sensor_colors[64];
uniform float sensor_radius = 9.0;

varying vec2 ground_position;
varying vec3 tile_color;
varying float face_light;

void vertex() {
    ground_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
    tile_color = COLOR.rgb;
    face_light = NORMAL.y > 0.5 ? 1.0 : 0.68;
}

void fragment() {
    vec3 color = tile_color * face_light;

    for (int i = 0; i < sensor_count; i++) {
        vec2 offset = ground_position - sensor_positions[i];

        if (max(abs(offset.x), abs(offset.y)) > sensor_radius + 1.0) {
            continue;
        }

        float distance_to_drone = length(offset);
        float aa = max(length(fwidth(ground_position)), 0.04);
        float inside = 1.0 - smoothstep(
            sensor_radius - aa, sensor_radius + aa, distance_to_drone
        );
        float ring = 1.0 - smoothstep(
            0.2, 0.2 + aa, abs(distance_to_drone - sensor_radius)
        );

        color = mix(color, sensor_colors[i].rgb, inside * 0.20);
        color = mix(color, sensor_colors[i].rgb, ring * 0.95);
    }

    ALBEDO = color;
}
