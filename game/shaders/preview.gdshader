shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_opaque, cull_disabled, shadows_disabled;
// A see-through copy of a model, for placing things and for work that is ordered but not built.
uniform vec4 tint : source_color = vec4(0.4, 0.95, 0.6, 0.6);
varying vec3 n;
void vertex() { n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz); }
void fragment() {
	float light = 0.62 + 0.38 * clamp(dot(n, normalize(vec3(0.35, 0.8, 0.45))), 0.0, 1.0);
	float edge = pow(max(0.0, 1.0 - abs(dot(normalize(NORMAL), normalize(VIEW)))), 2.0);
	ALBEDO = mix(tint.rgb, COLOR.rgb, 0.25) * light + tint.rgb * edge * 0.5;
	ALPHA = clamp(tint.a + edge * 0.35, 0.0, 1.0);
}
