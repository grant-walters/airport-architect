shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// The little crowns that drops throw up where they land, on hard ground near where the camera looks.
// COLOR.rgb and COLOR.a are chance numbers. Each splash lives a moment, then lands somewhere else.
global uniform float rain;
uniform vec3 tone : source_color = vec3(0.7);
uniform vec3 focus = vec3(0.0);      // x and z of the middle, y how wide the area is
uniform sampler2D edges : filter_linear, repeat_disable;
uniform vec4 area = vec4(0.0, 0.0, 1.0, 1.0);
uniform sampler2D shelter : filter_nearest, repeat_disable, hint_default_black;
uniform vec2 shelter_size = vec2(1.0);
varying float strength;
varying float age;
varying flat float kind;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() {
	float t = TIME * (3.2 + COLOR.b * 1.2) + COLOR.a * 17.0, turn = floor(t); age = fract(t); kind = turn + COLOR.r * 9.0;
	vec2 p = vec2(h(COLOR.rg * 91.0 + turn * 0.37), h(COLOR.gb * 77.0 - turn * 0.53)) * focus.y;
	p = focus.xz + mod(p - focus.xz + focus.y * 0.5, focus.y) - focus.y * 0.5;
	vec3 at = vec3(p.x, 0.03, p.y), to = CAMERA_POSITION_WORLD - at; float dist = length(to), pixel = dist * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y);
	float size = (0.06 + COLOR.g * COLOR.g * 0.13) * (0.35 + age * 0.9), show = max(size, pixel * 1.3);
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), to)), up = normalize(mix(vec3(0.0, 1.0, 0.0), cross(to / dist, side), 0.45));
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(at + side * VERTEX.x * show * 1.7 + up * (VERTEX.y + 0.5) * show * 1.3, 1.0);
	vec4 d = textureLod(edges, (p - area.xy) / area.zw, 0.0); float hard = smoothstep(-0.3, 0.3, max(max(d.x + 6.0, d.y), max(d.z, d.w)));
	vec2 s = p / shelter_size; if (s.x > 0.0 && s.y > 0.0 && s.x < 1.0 && s.y < 1.0) hard = textureLod(shelter, s, 0.0).r > 0.5 ? 0.0 : 1.0;
	float off = length(p - focus.xz) / (focus.y * 0.5);
	strength = COLOR.a > rain * 1.1 ? 0.0 : hard * clamp(size / show, 0.25, 1.0) * (1.0 - age) * smoothstep(1.0, 0.7, off) * smoothstep(130.0, 60.0, dist) * 0.95;
	if (strength <= 0.01) POSITION = vec4(2.0, 2.0, 2.0, 1.0);
}
void fragment() {
	// A low ring seen from the side, with a few beads above it
	vec2 p = vec2(UV.x * 2.0 - 1.0, 1.0 - UV.y); float ring = smoothstep(0.16, 0.02, abs(length(vec2(p.x, (p.y - 0.12) * 4.0)) - 0.35 - age * 0.45));
	float beads = 0.0; for (int i = 0; i < 5; i++) { float a = float(i) / 4.0 * 2.0 - 1.0 + (h(vec2(float(i), kind)) - 0.5) * 0.5; vec2 c = vec2(a * (0.25 + age * 0.55), 0.2 + (1.0 - a * a * 0.6) * age * (0.6 + h(vec2(kind, float(i))) * 1.2) * (1.6 - age * 1.5)); beads += smoothstep(0.10, 0.03, length(p - c)); }
	ALBEDO = tone; ALPHA = clamp(ring * 0.45 + beads, 0.0, 1.0) * strength;
}
