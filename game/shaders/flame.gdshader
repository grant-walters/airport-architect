shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Flames: glowing tongues that face the camera and flicker. COLOR.a is the strength.
varying flat float id;
void vertex() {
	float size = length(MODEL_MATRIX[0].xyz);
	vec4 at = VIEW_MATRIX * MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0);
	at.xy += VERTEX.xy * size * vec2(1.3, 2.0);
	POSITION = PROJECTION_MATRIX * at;
	VERTEX = at.xyz;
	id = float(INSTANCE_ID);
}
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float up = 0.5 - p.y * 0.5;
	p.x += sin(p.y * 5.0 + TIME * 11.0 + id * 2.1) * 0.16 * up;
	float w = mix(0.75, 0.12, up);
	float f = smoothstep(w, 0.0, abs(p.x)) * smoothstep(0.0, 0.2, up) * smoothstep(1.0, 0.55, up);
	ALBEDO = mix(vec3(1.0, 0.16, 0.02), vec3(1.0, 0.75, 0.25), f) * f * 2.2 * COLOR.a;
}
