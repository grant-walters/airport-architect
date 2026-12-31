shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Banks of fog that drift over the ground. A few flat sheets above each other, soft where they meet anything.
global uniform float mist;
global uniform float night;
global uniform vec2 blown;
uniform vec3 tone : source_color = vec3(0.8);
uniform float layer = 0.0;
uniform vec4 roof = vec4(0.0);      // the building area, where fog is thinner
#include "res://shaders/shelter.gdshaderinc"
uniform sampler2D depth : hint_depth_texture, filter_nearest, repeat_disable;
varying vec3 at;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	vec2 p = at.xz - blown * (0.6 + layer * 0.15) + layer * 137.0;
	float f = n(p * 0.0065) * 0.5 + n(p * 0.017 + 9.0) * 0.28 + n(p * 0.043 + 4.0) * 0.15 + n(p * 0.11) * 0.07;
	float bank = smoothstep(0.62 - mist * 0.22, 0.95 - mist * 0.20, f + 0.08);
	vec4 v = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth, SCREEN_UV).r, 1.0);
	float behind = -v.z / v.w + VERTEX.z, dist = -VERTEX.z;
	float slant = abs(dot(normalize(VIEW), mat3(VIEW_MATRIX) * vec3(0.0, 1.0, 0.0)));
	float inside = smoothstep(-3.0, 3.0, min(min(at.x - roof.x, roof.z - at.x), min(at.z - roof.y, roof.w - at.z)));
	float above = mix(1.0, 0.62, smoothstep(50.0, 260.0, CAMERA_POSITION_WORLD.y));      // thinner from high up, so the airport can still be run
	ALBEDO = tone;
	ALPHA = bank * mist * mix(0.30, 0.46, night) * above * smoothstep(0.0, 5.0, behind) * smoothstep(2.0, 18.0, dist) * mix(0.35, 1.0, smoothstep(0.02, 0.25, slant)) * smoothstep(1700.0, 900.0, dist) * (1.0 - inside * 0.85) * open_air(v.xyz / v.w, INV_VIEW_MATRIX);
}
