shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Falling rain. The drops live in a box that follows the camera and are moved here, so the game sends nothing per frame.
// COLOR.rgb is a drop's place in the box and COLOR.a its own chance number.
global uniform float rain;
global uniform float night;
global uniform vec2 wind;
global uniform vec2 blown;
uniform vec3 tone : source_color = vec3(0.7);
uniform vec3 box = vec3(64.0, 36.0, 64.0);
uniform float ahead = 26.0;      // how far in front of the camera the middle of the box is
uniform float tall = 1.15;       // length of a streak
uniform float wide = 0.009;
uniform float solid = 0.7;
#include "res://shaders/shelter.gdshaderinc"
uniform sampler2D depth : hint_depth_texture, filter_nearest, repeat_disable;
// Lamps near the camera, which light the drops that fall under them. w is how far down the light reaches.
uniform vec4 lamp_at[24];
uniform vec3 lamp_tone[24];
uniform int lamps = 0;
varying float strength;
varying vec3 lit;
void vertex() {
	float r = COLOR.a, fall = 8.5 + r * 3.0;
	vec3 look = -INV_VIEW_MATRIX[2].xyz, middle = CAMERA_POSITION_WORLD + look * ahead;
	vec3 p = COLOR.rgb * box + vec3(blown.x, -TIME * fall, blown.y);
	p = middle + mod(p - middle + box * 0.5, box) - box * 0.5;
	vec3 dir = normalize(vec3(wind.x, -fall, wind.y)), to = CAMERA_POSITION_WORLD - p; float dist = length(to);
	vec3 side = normalize(cross(dir, to)); float pixel = dist * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y), w = max(wide, pixel * 0.75);
	vec3 v = p + dir * VERTEX.y * tall * (0.7 + r * 0.6) + side * VERTEX.x * 2.0 * w;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(v, 1.0);
	bool dry = p.y < 4.5 && roofed(p.xz);
	vec3 half_ = box * 0.5, off = abs(p - middle) / half_; float inside = smoothstep(1.0, 0.75, max(off.x, max(off.y, off.z)));
	lit = tone; float glow = 0.0;
	for (int i = 0; i < lamps; i++) { vec3 d = p - lamp_at[i].xyz; float down = -d.y / lamp_at[i].w; if (down < 0.0 || down > 1.0) continue;
		float cone = smoothstep(0.75, 0.15, length(d.xz) / (1.0 - d.y * 0.85)) * (1.0 - down * 0.7); lit += lamp_tone[i] * cone; glow += cone; }
	strength = (dry || p.y < 0.0 || r > rain * 1.05) ? 0.0 : clamp(wide / w, 0.12, 1.0) * smoothstep(1.5, 9.0, dist) * inside * solid * mix(1.0, 0.75, night) * (1.0 + min(glow, 1.0) * night * 1.6);
	if (strength <= 0.0) POSITION = vec4(2.0, 2.0, 2.0, 1.0);
}
void fragment() {
	vec4 v = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth, SCREEN_UV).r, 1.0);      // what lies behind the drop
	ALBEDO = lit; ALPHA = open_air(v.xyz / v.w, INV_VIEW_MATRIX) * min(strength, 0.95) * (1.0 - abs(UV.x * 2.0 - 1.0)) * smoothstep(0.0, 0.5, UV.y) * smoothstep(1.0, 0.85, UV.y);
}
