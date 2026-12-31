shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Lamps mirrored in wet paving: a streak on the ground where the light would bounce toward the camera.
// Uses the same batch as light_point.gdshader. "edges" is the map from Paving.cs that says what is paved.
global uniform float night;
global uniform float wet;
global uniform float mist;
uniform sampler2D edges : filter_linear, repeat_disable;
uniform vec4 area = vec4(0.0, 0.0, 1.0, 1.0);
varying float bright;
varying vec3 tone;
varying vec2 at;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() {
	vec3 spot = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz, to = CAMERA_POSITION_WORLD - spot;
	float far = max(length(to.xz), 0.1), high = max(spot.y, 0.05), slope = clamp(max(CAMERA_POSITION_WORLD.y, 0.3) / far, 0.05, 3.0);
	vec2 dir = to.xz / far;
	float mid = far * high / (high + max(CAMERA_POSITION_WORLD.y, 0.3)), wide = min(COLOR.a, 1.6) * (0.42 + high * 0.03), long_ = min(wide * 1.6 + (0.5 + high * 0.28) / slope, far * 0.5);
	vec2 p = spot.xz + dir * (mid + VERTEX.y * 2.0 * long_) + vec2(-dir.y, dir.x) * VERTEX.x * 2.0 * wide;
	at = p;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(p.x, 0.06, p.y, 1.0);
	tone = COLOR.rgb; if (int(MODEL_MATRIX[1].y + 0.5) == 2) tone = mix(MODEL_MATRIX[2].xyz, tone, smoothstep(-0.08, 0.08, dot(dir, MODEL_MATRIX[0].xz)));
	float on = 1.0; if (INSTANCE_CUSTOM.x > 0.0) on = step(fract(TIME * INSTANCE_CUSTOM.x + INSTANCE_CUSTOM.z), INSTANCE_CUSTOM.y);
	bright = on * min(INSTANCE_CUSTOM.w, 2.5) * smoothstep(0.1, 0.7, night) * wet * 0.75 * exp(-far * mist * 0.003) * smoothstep(30.0, 14.0, spot.y) * mix(1.0, 0.45, smoothstep(0.3, 1.5, slope));
}
void fragment() {
	vec4 d = texture(edges, (at - area.xy) / area.zw); float paved = smoothstep(-0.5, 1.0, max(max(d.x + 6.0, d.y), max(d.z, d.w)));
	vec2 p = UV * 2.0 - 1.0; float k = pow(max(0.0, 1.0 - abs(p.x)), 2.0) * pow(max(0.0, 1.0 - abs(p.y)), 1.5);
	ALBEDO = tone * k * bright * paved * (0.55 + n(at * 1.7) * 0.6);
}
