shader_type spatial;
render_mode cull_disabled, depth_draw_never;
// Outside windows. The ends of each pane are folded away, so a row of panes reads as one long window.
global uniform float night;
void vertex() {
	float along_x = length(MODEL_MATRIX[0].xyz), along_z = length(MODEL_MATRIX[2].xyz);
	bool end = along_x > along_z ? abs(NORMAL.x) > 0.5 : abs(NORMAL.z) > 0.5;
	if (end || abs(NORMAL.y) > 0.5) VERTEX = vec3(0.0);
}
void fragment() {
	float edge = pow(max(0.0, 1.0 - abs(dot(normalize(NORMAL), normalize(VIEW)))), 3.0);
	ALBEDO = vec3(0.2, 0.36, 0.42);
	ROUGHNESS = 0.05;
	METALLIC = 0.3;
	EMISSION = vec3(1.0, 0.72, 0.4) * 0.05 * night;
	ALPHA = 0.16 + edge * 0.45;
}
