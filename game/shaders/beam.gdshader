shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// The turning beam of the airfield beacon. A long flat blade that always shows its wide side to the camera.
global uniform float night;
global uniform float mist;
uniform vec3 light : source_color = vec3(1.0);
void vertex() {
	vec3 from = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz, along = normalize((MODEL_MATRIX * vec4(1.0, 0.0, 0.0, 0.0)).xyz), mid = from + along * UV.x * 70.0;
	vec3 side = normalize(cross(along, CAMERA_POSITION_WORLD - mid));
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(mid + side * (UV.y - 0.5) * 2.0 * (0.25 + UV.x * 4.5), 1.0);
}
void fragment() { ALBEDO = light * pow(max(0.0, 1.0 - UV.x), 2.0) * pow(max(0.0, 1.0 - abs(UV.y * 2.0 - 1.0)), 1.5) * night * (0.10 + mist * 0.35) * smoothstep(0.0, 0.02, UV.x); }
