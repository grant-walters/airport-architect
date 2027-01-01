shader_type spatial;
// Every building of the town on the horizon. COLOR is the wall. INSTANCE_CUSTOM: x kind (0 home, 1 stone, 2 glass, 3 plain), y chance, z height.
// Windows get coarser as they get smaller on the screen, so they never flicker.
global uniform float night;
global uniform float rain;
global uniform float mist;
varying vec3 size;
varying vec3 at;
varying vec3 flat_;
varying flat vec4 own;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() { size = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz)); at = VERTEX * size; flat_ = NORMAL; own = INSTANCE_CUSTOM; }
void fragment() {
	int kind = int(own.x + 0.5); vec3 c = COLOR.rgb, glow = vec3(0.0); float rough = 0.9;
	bool top = UV.x > 0.5 && kind < 3;
	if (top) c = kind == 0 ? mix(vec3(0.10, 0.045, 0.035), vec3(0.07, 0.072, 0.078), step(0.45, own.y)) : vec3(0.15, 0.15, 0.155);
	else if (kind < 3) {
		vec2 p = vec2(abs(flat_.x) > 0.5 ? at.z : at.x, at.y); float px = max(length(vec2(dFdx(p.x), dFdy(p.x))), length(vec2(dFdx(p.y), dFdy(p.y))));
		vec2 cell = kind == 0 ? vec2(3.6, 3.2) : kind == 1 ? vec2(3.4, 3.6) : vec2(2.6, 3.8); float grow = exp2(ceil(max(0.0, log2(px * 1.3 / cell.x)))); cell *= grow;
		vec2 f = fract(p / cell), id = floor(p / cell); float sharp = clamp(1.6 - px * 0.9, 0.0, 1.0);
		vec2 hole = kind == 2 ? vec2(0.90, 0.72) : vec2(0.44, 0.52); vec2 q = abs(f - 0.5) * 2.0; float win = mix(hole.x * hole.y, step(q.x, hole.x) * step(q.y, hole.y), sharp) * step(kind == 0 ? 0.6 : 1.0, p.y);
		if (kind == 0) win *= step(p.y, size.y * 0.56);
		c = mix(c, kind == 2 ? c * 0.55 + vec3(0.02, 0.035, 0.05) : vec3(0.045, 0.055, 0.065), win * (kind == 2 ? 0.8 : 0.75)); rough = mix(0.9, kind == 2 ? 0.12 : 0.4, win);
		float r = h(id + own.y * 91.0 + floor(flat_.xz * 3.0)), lit = step(kind == 0 ? 0.50 : 0.60, r); vec2 q2 = abs(f - 0.5) * 2.0;
		glow = mix(vec3(1.0, 0.66, 0.33), vec3(0.85, 0.92, 1.0), kind == 2 ? step(0.86, r) : 0.0) * lit * (0.35 + h(id + 7.0) * 0.9) * mix(0.55, 1.3, sharp) * step(q2.x, max(hole.x, 0.6)) * step(q2.y, max(hole.y, 0.55)) * step(kind == 0 ? 0.6 : 1.0, p.y);
		if (kind == 0) glow *= step(p.y, size.y * 0.56);
		if (own.z > 120.0) glow += vec3(0.6, 0.8, 1.0) * smoothstep(size.y - 7.0, size.y - 3.0, at.y) * step(0.5, fract(own.y * 13.0)) * 0.9;      // a lit crown on some of the tallest
	}
	ALBEDO = c; ROUGHNESS = rough; SPECULAR = 0.4; EMISSION = glow * night * (1.4 + rain * 3.0 + mist * 1.5);
}
