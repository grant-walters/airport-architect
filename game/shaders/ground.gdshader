shader_type spatial;
// Grass, and everything paved on it. "edges" holds how many metres each point is inside the runway, taxiway, apron and road
// (negative outside), so shoulders and edge lines follow any shape that Paving.cs is given.
uniform sampler2D edges : filter_linear, repeat_disable;
uniform sampler2D soil : filter_linear, repeat_disable;   // the same for bare earth and gravel, on airfields that have any
uniform bool earthy = false;
uniform vec4 area = vec4(0.0, 0.0, 1.0, 1.0);
varying vec2 at;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz; }
void fragment() {
	float px = max(length(dFdx(at)), length(dFdy(at)));
	vec2 wide = max(abs(dFdx(at)), abs(dFdy(at)));
	float near = clamp(1.3 - px * 2.0, 0.0, 1.0);
	// Grass
	float big = n(at * 0.012) * 0.6 + n(at * 0.05) * 0.4, small = n(at * 0.9);
	float mow = smoothstep(0.45, 0.55, fract(at.y / 18.0)) * 0.05;
	vec3 c = mix(vec3(0.10, 0.17, 0.055), vec3(0.20, 0.23, 0.085), big) * (0.85 + small * 0.2 + mow);
	float rough = 1.0;
	vec2 uv = (at - area.xy) / area.zw;
	vec4 d = texture(edges, uv);
	if (earthy && uv.x > 0.0 && uv.y > 0.0 && uv.x < 1.0 && uv.y < 1.0) {
		// Packed earth: ragged edges, pale where wheels have gone, damp patches
		vec2 s = texture(soil, uv).rg; float rag = (n(at * 0.55) - 0.5) * 2.2 + (small - 0.5) * 0.9, soft = max(px, 0.5);
		float patch_ = n(at * 0.07) * 0.6 + n(at * 0.31) * 0.4, pebble = mix(0.5, n(at * 6.0) * 0.5 + n(at * 17.0) * 0.5, near);
		vec3 dirt = mix(vec3(0.225, 0.150, 0.088), vec3(0.330, 0.240, 0.150), patch_) * (0.88 + pebble * 0.24);
		vec3 stones = mix(vec3(0.200, 0.186, 0.165), vec3(0.290, 0.272, 0.240), patch_) * (0.78 + pebble * 0.44);
		c = mix(c, vec3(0.19, 0.17, 0.075) * (0.85 + small * 0.3), smoothstep(-3.0, 0.5, max(s.x, s.y) + rag) * 0.75);     // thin grass at the side
		c = mix(c, stones, smoothstep(-soft, soft, s.y + rag * 0.45)); c = mix(c, dirt, smoothstep(-soft, soft, s.x + rag * 0.7));
	}
	if (uv.x > 0.0 && uv.y > 0.0 && uv.x < 1.0 && uv.y < 1.0 && max(max(d.x + 7.0, d.y), max(d.z, d.w)) > -4.0) {
		vec4 on = clamp(d / max(px, 0.02) + 0.5, 0.0, 1.0);
		float shoulder = clamp((d.x + 6.0) / max(px, 0.02) + 0.5, 0.0, 1.0);
		float grain = mix(0.5, n(at * 9.0) * 0.5 + n(at * 23.0) * 0.5, near), blotch = n(at * 0.11) * 0.6 + n(at * 0.37) * 0.4;
		float asphalt = 0.86 + blotch * 0.2 + (grain - 0.5) * 0.22;
		// Worn earth where grass meets paving
		float edge = max(max(d.x + 6.0, d.y), max(d.z, d.w));
		c = mix(c, vec3(0.16, 0.13, 0.075), smoothstep(-2.2, 0.0, edge + (small - 0.5) * 1.4) * 0.6);
		// Taxiway: paler shoulders outside a double yellow line
		vec3 taxi = mix(vec3(0.150, 0.146, 0.138), vec3(0.086, 0.089, 0.094), clamp((d.y - 2.6) / max(px, 0.05) + 0.5, 0.0, 1.0)) * asphalt;
		float yellow = clamp((0.11 - abs(abs(d.y - 2.6) - 0.24)) / max(px, 0.02) + 0.5, 0.0, 1.0) * clamp(0.3 / px, 0.0, 1.0);
		float open = clamp((-d.z - 0.4) / max(px, 0.02), 0.0, 1.0);     // no edge line along the apron
		taxi = mix(taxi, vec3(0.62, 0.39, 0.05), yellow * open * 0.9);
		c = mix(c, taxi, on.y);
		// Apron: concrete slabs, each a little different
		vec2 slab = at / 7.5, id = floor(slab), f = abs(fract(slab + 0.5) - 0.5) * 7.5;
		vec2 joint = clamp((0.05 - f) / max(wide, vec2(0.02)) + 0.5, 0.0, 1.0) * clamp(0.1 / wide, 0.0, 1.0);
		vec3 concrete = vec3(0.250, 0.243, 0.222) * (0.90 + h(id) * 0.12 * clamp(2.0 - px, 0.0, 1.0) + (blotch - 0.5) * 0.16 + (grain - 0.5) * 0.10);
		concrete *= 1.0 - max(joint.x, joint.y) * 0.45;
		c = mix(c, concrete, on.z);
		// Roads
		c = mix(c, vec3(0.062, 0.064, 0.068) * asphalt, on.w);
		// Runway: shoulder, then darker asphalt with a white edge line
		c = mix(c, vec3(0.135, 0.132, 0.126) * asphalt, shoulder);
		float seam = clamp((0.03 - abs(fract(at.y / 7.5) - 0.5) * 7.5) / max(wide.y, 0.02) + 0.5, 0.0, 1.0) * clamp(0.06 / wide.y, 0.0, 1.0);
		vec3 strip = vec3(0.050, 0.052, 0.056) * asphalt * (1.0 - seam * 0.3);
		float white = clamp((0.45 - abs(d.x - 1.2)) / max(px, 0.02) + 0.5, 0.0, 1.0) * clamp(0.9 / px, 0.0, 1.0);
		c = mix(c, mix(strip, vec3(0.70, 0.70, 0.67), white * 0.92), on.x);
		rough = mix(1.0, 0.86, max(max(on.x, on.y), max(on.z, on.w)));
	}
	ALBEDO = c;
	ROUGHNESS = rough; SPECULAR = mix(0.35, 0.1, step(0.99, rough));
}
