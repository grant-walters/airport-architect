shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
// Light standing up from the edges of a dragged area. For a room it is the walls to come, with a clear top edge.
uniform vec4 tint : source_color = vec4(0.4, 0.95, 0.65, 1.0);
uniform float fade = 1.0;
uniform float solid = 0.0;
void fragment() {
	float up = UV.y, px = max(fwidth(up), 1e-4), top = 1.0 - smoothstep(px * 1.2, px * 2.4, 1.0 - up);
	float a = mix(0.42 * pow(max(0.0, 1.0 - up), 2.0), 0.20 + 0.16 * (1.0 - up), solid);
	ALBEDO = mix(tint.rgb, vec3(1.0), top * solid * 0.6);
	ALPHA = max(a, top * solid * 0.9) * fade * tint.a;
}
