shader_type spatial;
render_mode unshaded;

uniform vec2 drone_one;
uniform vec2 drone_two;
uniform float sensor_radius = 9.0;

varying vec2 ground_position;
varying vec3 tile_color;
varying float face_light;

void vertex() {
    ground_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
    tile_color = COLOR.rgb;
    face_light = NORMAL.y > 0.5 ? 1.0 : 0.68;
}

vec3 footprint(vec3 base, vec2 center, vec3 tint) {
    float d = distance(ground_position, center);
    float aa = max(fwidth(d), 0.035);

    float inside = 1.0 - smoothstep(sensor_radius - aa, sensor_radius + aa, d);
    float ring = 1.0 - smoothstep(0.20, 0.20 + aa, abs(d - sensor_radius));

    return mix(mix(base, tint, 0.22 * inside), tint, 0.95 * ring);
}

void fragment() {
    vec3 color = tile_color * face_light;
    color = footprint(color, drone_one, vec3(0.38, 1.0, 0.96));
    color = footprint(color, drone_two, vec3(1.0, 0.79, 0.32));
    ALBEDO = color;
}
