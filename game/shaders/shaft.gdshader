shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// The cone of light under a lamp, which only shows when rain or fog hangs in the air. Always turned to the camera.
// COLOR.rgb is the light. INSTANCE_CUSTOM: x height, y how wide it is at the ground, zw how far the foot is moved aside.
global uniform float night;
global uniform float rain;
global uniform float mist;
varying vec2 q;
varying vec2 across;      // metres from the middle, and half the width there, so the two triangles agree
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() {
	vec3 top = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz, to = CAMERA_POSITION_WORLD - top; float down = UV.y;
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), vec3(to.x, 0.0, to.z) + vec3(0.001)));
	vec3 mid = top + vec3(INSTANCE_CUSTOM.z * down, -INSTANCE_CUSTOM.x * down, INSTANCE_CUSTOM.w * down);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(mid + side * (UV.x - 0.5) * 2.0 * mix(0.25, INSTANCE_CUSTOM.y, down), 1.0);
	across = vec2((UV.x - 0.5) * 2.0, 1.0) * mix(0.25, INSTANCE_CUSTOM.y, down);
	q = vec2((UV.x - 0.5) * 2.0 * INSTANCE_CUSTOM.y * 6.0, down * INSTANCE_CUSTOM.x); float flat_ = abs(normalize(to).y);
	COLOR.a = night * (rain * 0.55 + mist * 0.9) * mix(1.0, 0.25, smoothstep(0.5, 0.95, flat_));
}
void fragment() {
	float x = abs(across.x / max(across.y, 0.01)), k = pow(max(0.0, 1.0 - x), 1.4) * pow(max(0.0, 1.0 - UV.y), 1.3);
	float row = floor(q.x * 2.0), fall = fract(q.y * 0.35 - TIME * (3.0 + h(vec2(row, 1.0)) * 1.5) + h(vec2(row, 3.0))), streak = smoothstep(0.5, 0.0, fall) * step(0.45, h(vec2(row, 7.0)));
	ALBEDO = COLOR.rgb * k * COLOR.a * (0.16 + streak * rain * 0.22);
}
