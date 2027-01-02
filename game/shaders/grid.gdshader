shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
// The building grid: thin lines every tile, strongest around the mouse, with a heavier line every few tiles.
uniform float cell = 9.0;
uniform vec2 origin;
uniform vec2 focus;
// Five for the airfield. Nine for the terminal designer, where the heavier lines are the airfield's own tiles.
uniform float major = 5.0;
uniform float heavy = 1.5;
uniform float reach = 120.0;
uniform float shown = 1.0;
uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 0.16);
varying vec3 at;
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
float line(vec2 p, float wide) {
	vec2 w = max(fwidth(p), vec2(1e-5)), d = abs(fract(p - 0.5) - 0.5);
	vec2 k = 1.0 - smoothstep(vec2(wide), vec2(wide) + w * 1.4, d);
	return max(k.x, k.y);
}
void fragment() {
	vec2 p = (at.xz - origin) / cell;
	float near = 1.0 - smoothstep(reach * 0.25, reach, distance(at.xz, focus));
	ALBEDO = tint.rgb;
	ALPHA = max(line(p, 0.006), line(p / major, 0.015 / major) * heavy) * tint.a * (0.18 + 0.82 * near) * shown * (1.0 - smoothstep(700.0 * shown, 700.0 * shown + 60.0, distance(at.xz, focus)));
}
