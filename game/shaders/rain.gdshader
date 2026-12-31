shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Falling rain. The drops live in a box that follows the camera and are moved here, so the game sends nothing per frame.
// COLOR.rgb is a drop's place in the box and COLOR.a its own chance number.
global uniform float rain;
global uniform vec2 wind;
global uniform vec2 blown;
uniform vec3 tone : source_color = vec3(0.7);
uniform vec4 roof = vec4(0.0);        // a building shown without its roof: left, top, right, bottom. It stays dry inside.
varying float strength;
const vec3 BOX = vec3(64.0, 36.0, 64.0);
void vertex() {
	float r = COLOR.a, fall = 9.0 + r * 3.0;
	vec3 look = -INV_VIEW_MATRIX[2].xyz, middle = CAMERA_POSITION_WORLD + look * 26.0;
	vec3 p = COLOR.rgb * BOX + vec3(blown.x, -TIME * fall, blown.y);
	p = middle + mod(p - middle + BOX * 0.5, BOX) - BOX * 0.5;
	vec3 dir = normalize(vec3(wind.x, -fall, wind.y)), to = CAMERA_POSITION_WORLD - p; float dist = length(to);
	vec3 side = normalize(cross(dir, to)); float pixel = dist * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y), wide = max(0.007, pixel * 0.55);
	vec3 v = p + dir * VERTEX.y * (0.55 + r * 0.5) + side * VERTEX.x * 2.0 * wide;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(v, 1.0);
	bool dry = p.y < 5.0 && p.x > roof.x && p.x < roof.z && p.z > roof.y && p.z < roof.w;
	strength = (dry || r > rain * 1.05) ? 0.0 : clamp(0.007 / wide, 0.18, 1.0) * smoothstep(1.0, 5.0, dist) * smoothstep(34.0, 20.0, dist) * 0.62;
	if (strength <= 0.0) POSITION = vec4(2.0, 2.0, 2.0, 1.0);
}
void fragment() { ALBEDO = tone; ALPHA = strength * (1.0 - abs(UV.x * 2.0 - 1.0)) * smoothstep(0.0, 0.4, UV.y) * smoothstep(1.0, 0.8, UV.y); }
