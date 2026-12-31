shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Every small lamp on the airfield and on planes, drawn as a soft dot that never shrinks below a few pixels.
// COLOR.a is the size in metres. INSTANCE_CUSTOM: x flashes a second (0 = steady), y share of time on, z offset, w brightness.
// The instance's own axes carry more: Y.y = 1 plain, 2 one color toward X and the color in Z from behind,
// 3 white from above the slope in Y.x and red from below it, seen from X.
global uniform float night;
global uniform float mist;
varying float bright;
varying vec3 tone;
void vertex() {
	vec3 spot = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec4 at = VIEW_MATRIX * vec4(spot, 1.0);
	float dist = -at.z;
	float pixel = abs(dist * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y));
	float size = max(COLOR.a, pixel * 3.0), shrink = COLOR.a / size;
	size *= 1.0 + mist * 1.8;      // fog glows round a lamp
	at.xyz += normalize(-at.xyz) * min(0.5, dist * 0.1);
	at.xy += VERTEX.xy * 2.0 * size;
	POSITION = PROJECTION_MATRIX * at;
	tone = COLOR.rgb;
	vec3 to = CAMERA_POSITION_WORLD - spot; int kind = int(MODEL_MATRIX[1].y + 0.5);
	if (kind == 2) tone = mix(MODEL_MATRIX[2].xyz, tone, smoothstep(-0.08, 0.08, dot(normalize(to.xz), MODEL_MATRIX[0].xz)));
	else if (kind == 3) tone = mix(vec3(1.0, 0.03, 0.01), vec3(1.0, 0.93, 0.80), smoothstep(-0.002, 0.002, to.y / max(length(to.xz), 0.1) - MODEL_MATRIX[1].x));
	float on = 1.0;
	if (INSTANCE_CUSTOM.x > 0.0) on = step(fract(TIME * INSTANCE_CUSTOM.x + INSTANCE_CUSTOM.z), INSTANCE_CUSTOM.y);
	bright = on * INSTANCE_CUSTOM.w * mix(0.12, 1.0, smoothstep(0.1, 0.7, max(night, mist * 0.6))) * mix(0.35, 1.0, clamp(shrink * 2.0, 0.0, 1.0)) * exp(-dist * mist * 0.0022);
}
void fragment() {
	float r = length(UV - 0.5) * 2.0 * (1.0 + mist * 0.4);
	float k = 1.0 + mist * 1.8, core = smoothstep(0.32 / k, 0.12 / k, r), halo = pow(max(0.0, 1.0 - r), 2.5);
	ALBEDO = (tone * (halo * mix(0.55, 0.40, mist) + core * 1.6) + vec3(core * 0.7)) * bright;
}
