shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
// Smoke and foam: soft, uneven blobs that always face the camera. COLOR.a is how thick the puff is.
global uniform float night;
varying flat float id;
void vertex() {
	float size = length(MODEL_MATRIX[0].xyz);
	vec4 at = VIEW_MATRIX * MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0);
	at.xy += VERTEX.xy * size * 1.5;
	POSITION = PROJECTION_MATRIX * at;
	VERTEX = at.xyz;
	id = float(INSTANCE_ID);
}
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
void fragment() {
	vec2 p = UV * 2.0 - 1.0, q = UV * 3.5 + id * 7.3;
	float lumps = noise(q) * 0.6 + noise(q * 2.3) * 0.4;
	float body = smoothstep(1.0, 0.25, length(p) + (lumps - 0.5) * 0.7);
	vec3 c = pow(COLOR.rgb, vec3(2.2));
	ALBEDO = c * mix(0.75, 1.25, clamp(0.5 - p.y * 0.4 + (lumps - 0.5), 0.0, 1.0)) * mix(1.0, 0.16, night);
	ALPHA = body * COLOR.a;
}
