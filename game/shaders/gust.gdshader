shader_type spatial;
render_mode depth_draw_opaque, cull_disabled, shadows_disabled;
// Leaves and grass that a strong wind carries low over the ground, near where the camera looks. COLOR holds chance numbers.
global uniform vec2 wind;
global uniform vec2 blown;
global uniform float rain;
uniform vec3 focus = vec3(0.0);      // x and z of the middle, y how wide the area is
uniform sampler2D shelter : filter_nearest, repeat_disable, hint_default_black;
uniform vec2 shelter_size = vec2(1.0);
varying vec3 tint;
void vertex() {
	float blow = length(wind), own = COLOR.a, w = focus.y, t = TIME * (2.0 + own * 3.0) + own * 40.0; vec2 dir = wind / max(blow, 0.1), side = vec2(-dir.y, dir.x);
	vec2 p = COLOR.rg * w + blown * (0.75 + own * 0.5) + side * (sin(t * 0.7) * 1.6 + sin(t * 0.23) * 3.0) + dir * sin(t * 0.9) * 1.2;
	p = focus.xz + mod(p - focus.xz + w * 0.5, w) - w * 0.5;
	float hop = abs(sin(t * 0.45 + COLOR.b * 6.0)), high = 0.05 + hop * hop * (0.4 + COLOR.b * COLOR.b * 5.0);
	vec3 at = vec3(p.x, high, p.y); float dist = distance(at, CAMERA_POSITION_WORLD), pixel = dist * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y), size = max(0.10 + COLOR.g * 0.12, pixel * 1.7);
	float a = t * 2.3, b = t * 1.7; mat3 turn = mat3(vec3(cos(a), 0.0, -sin(a)), vec3(0.0, 1.0, 0.0), vec3(sin(a), 0.0, cos(a))) * mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, cos(b), sin(b)), vec3(0.0, -sin(b), cos(b)));
	vec2 s = p / shelter_size; bool dry = s.x > 0.0 && s.y > 0.0 && s.x < 1.0 && s.y < 1.0 && textureLod(shelter, s, 0.0).r > 0.5;
	float off = length(p - focus.xz) / (w * 0.5), share = clamp((blow - 5.0) / 11.0, 0.0, 1.0) * (1.0 - rain * 0.7);
	POSITION = dry || own > share || off > 1.0 || dist > 170.0 ? vec4(2.0, 2.0, 2.0, 1.0) : PROJECTION_MATRIX * VIEW_MATRIX * vec4(at + turn * (vec3(VERTEX.x * 0.6, VERTEX.y, 0.0) * size), 1.0);
	NORMAL = mat3(VIEW_MATRIX) * vec3(0.0, 1.0, 0.0);
	tint = COLOR.b < 0.35 ? vec3(0.30, 0.17, 0.05) : COLOR.b < 0.6 ? vec3(0.38, 0.27, 0.07) : COLOR.b < 0.85 ? vec3(0.12, 0.17, 0.05) : vec3(0.33, 0.31, 0.20);
}
void fragment() { if (length((UV - 0.5) * vec2(2.0, 2.0)) > 1.0) discard; ALBEDO = tint; ROUGHNESS = 1.0; SPECULAR = 0.1; }
