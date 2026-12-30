shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
// A propeller turning too fast to see.
void fragment() {
	float r = length(UV - 0.5) * 2.0;
	ALBEDO = mix(vec3(0.05), vec3(0.8), smoothstep(0.87, 0.9, r));
	ALPHA = (0.1 + 0.08 * smoothstep(0.87, 0.9, r)) * (1.0 - smoothstep(0.97, 1.0, r));
}
