shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Every small lamp on the airfield and on planes, drawn as a soft dot that never shrinks below a few pixels.
// COLOR.a is the size in metres. INSTANCE_CUSTOM: x flashes a second (0 = steady), y share of time on, z offset, w brightness.
global uniform float night;
varying float bright;
void vertex() {
	vec4 at = VIEW_MATRIX * MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0);
	float dist = -at.z;
	float pixel = dist * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y);
	pixel = abs(pixel);
	float size = max(COLOR.a, pixel * 3.0);
	float shrink = COLOR.a / size;
	at.xyz += normalize(-at.xyz) * min(0.5, dist * 0.1);
	at.xy += VERTEX.xy * 2.0 * size;
	POSITION = PROJECTION_MATRIX * at;
	float on = 1.0;
	if (INSTANCE_CUSTOM.x > 0.0) on = step(fract(TIME * INSTANCE_CUSTOM.x + INSTANCE_CUSTOM.z), INSTANCE_CUSTOM.y);
	bright = on * INSTANCE_CUSTOM.w * mix(0.12, 1.0, smoothstep(0.1, 0.7, night)) * mix(0.35, 1.0, clamp(shrink * 2.0, 0.0, 1.0));
}
void fragment() {
	float r = length(UV - 0.5) * 2.0;
	float core = smoothstep(0.32, 0.12, r), halo = pow(max(0.0, 1.0 - r), 2.5);
	ALBEDO = (COLOR.rgb * (halo * 0.55 + core * 1.6) + vec3(core * 0.7)) * bright;
}
