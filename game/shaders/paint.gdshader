shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
// Painted lines and numbers on paving, slightly worn. COLOR.a is how strong the paint is.
global uniform float wet;
varying vec2 at;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz; NORMAL = vec3(0.0, 1.0, 0.0); }
void fragment() {
	float px = max(length(dFdx(at)), length(dFdy(at)));
	float wear = mix(0.5, n(at * 7.0) * 0.6 + n(at * 1.3) * 0.4, clamp(1.4 - px * 3.0, 0.0, 1.0));
	ALBEDO = COLOR.rgb;
	ALPHA = COLOR.a * (0.97 - smoothstep(0.55, 0.95, wear) * 0.45);
	ROUGHNESS = mix(0.8, 0.3, wet); SPECULAR = mix(0.3, 0.5, wet); ALBEDO *= 1.0 - wet * 0.25;
}
