shader_type spatial;
// Grass, and everything paved on it. "edges" holds how many metres each point is inside the runway, taxiway, apron and road
// (negative outside), so shoulders and edge lines follow any shape that Paving.cs is given.
uniform sampler2D edges : filter_linear, repeat_disable;
uniform sampler2D soil : filter_linear, repeat_disable;   // the same for bare earth and gravel, on airfields that have any
uniform bool earthy = false;
uniform bool country = false;      // farmland around the airfield, and a road that runs on past its ends
uniform vec4 land = vec4(0.0);    // the airfield's own land: left, top, right, bottom
uniform float road = 0.0;
uniform vec4 area = vec4(0.0, 0.0, 1.0, 1.0);
global uniform float wet;
global uniform float rain;
global uniform vec2 wind;
global uniform vec2 blown;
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
	if (country) {
		// Long grass away from anything built, clumps, dry patches and clover
		float clump = n(at * 0.22) * 0.55 + n(at * 0.55 + 7.0) * 0.45, tuft = mix(0.5, n(at * 3.1), clamp(1.6 - px * 3.0, 0.0, 1.0));
		float blade = mix(0.5, n(at * vec2(19.0, 8.0)) * 0.5 + n(at * vec2(9.0, 27.0)) * 0.5, near);
		c *= (0.80 + clump * 0.30 + (tuft - 0.5) * 0.34) * (0.72 + blade * 0.56);
		c = mix(c, vec3(0.27, 0.235, 0.095), smoothstep(0.60, 0.85, n(at * 0.035 + 3.0) * 0.7 + clump * 0.3) * 0.55);
		c = mix(c, vec3(0.075, 0.150, 0.045), smoothstep(0.62, 0.80, n(at * 0.06 - 9.0)) * 0.5);
		// Fields with crops in rows
		float out_ = max(max(land.x - at.x, at.x - land.z), max(land.y - at.y, at.y - road)) - 62.0;
		if (out_ > -2.0) {
			vec2 size = vec2(190.0, 130.0), f = (at - land.zy) / size, id = floor(f), q = (fract(f) - 0.5) * size;
			float d = min(min(size.x * 0.5 - abs(q.x), size.y * 0.5 - abs(q.y)) - 5.0, min(out_, abs(at.y - road) - 12.0)) + (small - 0.5) * 1.5, pick = h(id), turn = h(id + 3.7);
			vec3 crop = pick < 0.24 ? vec3(0.40, 0.31, 0.115) : pick < 0.44 ? vec3(0.085, 0.165, 0.045) : pick < 0.58 ? vec3(0.185, 0.125, 0.080) : pick < 0.76 ? vec3(0.245, 0.255, 0.085) : c;
			float across = turn < 0.5 ? at.x : at.y, row = abs(fract(across / 2.4) - 0.5) * 2.0, wide_ = clamp(1.4 - px * 1.1, 0.0, 1.0);
			float lane = smoothstep(0.90, 0.97, abs(fract(across / 21.0) - 0.5) * 2.0) * clamp(2.0 - px * 0.7, 0.0, 1.0);
			if (pick < 0.76) crop *= (0.90 + big * 0.2) * (1.0 - (smoothstep(0.35, 0.75, row) - 0.4) * 0.30 * wide_) * (1.0 - lane * 0.22) * (0.94 + small * 0.12);
			c = mix(c, crop, smoothstep(0.0, max(px, 0.8), d));
		}
	}
	// Wind runs over the grass in waves
	float blow = length(wind), soak = 1.0, hold = 0.0;
	if (blow > 1.0) { vec2 dir = wind / blow, q = at - blown * 1.3, g = vec2(dot(q, dir), dot(q, vec2(-dir.y, dir.x)));
		float wave = n(g * vec2(0.075, 0.021)) * 0.6 + n(g * vec2(0.19, 0.055) + 5.0) * 0.4;
		c *= 1.0 + (smoothstep(0.38, 0.78, wave) - 0.32) * clamp((blow - 2.0) / 11.0, 0.0, 1.0) * 0.55; }
	float rough = 1.0;
	vec2 uv = (at - area.xy) / area.zw;
	vec4 d = texture(edges, uv);
	if (earthy && uv.x > 0.0 && uv.y > 0.0 && uv.x < 1.0 && uv.y < 1.0) {
		// Packed earth: ragged edges, pale where wheels have gone, damp patches
		vec2 s = texture(soil, uv).rg; float rag = (n(at * 0.55) - 0.5) * 2.2 + (small - 0.5) * 0.9, soft = max(px, 0.5);
		float patch_ = n(at * 0.07) * 0.6 + n(at * 0.31) * 0.4, pebble = mix(0.5, n(at * 6.0) * 0.5 + n(at * 17.0) * 0.5, near);
		vec3 dirt = mix(vec3(0.225, 0.150, 0.088), vec3(0.330, 0.240, 0.150), patch_) * (0.88 + pebble * 0.24);
		vec3 stones = mix(vec3(0.200, 0.186, 0.165), vec3(0.290, 0.272, 0.240), patch_) * (0.78 + pebble * 0.44);
		float worn = n(at * vec2(0.09, 0.7)) * 0.5 + n(at * vec2(0.7, 0.09)) * 0.5;
		dirt *= 0.90 + worn * 0.22; dirt = mix(dirt, dirt * vec3(0.70, 0.68, 0.68), smoothstep(0.62, 0.80, n(at * 0.13 + 31.0)) * 0.55);      // damp hollows
		dirt = mix(dirt, vec3(0.40, 0.36, 0.30), smoothstep(0.70, 0.86, n(at * 3.3) * 0.5 + pebble * 0.5) * 0.45 * near);                                                      // small stones
		dirt = mix(dirt, vec3(0.17, 0.19, 0.070) * (0.8 + small * 0.4), smoothstep(0.57, 0.72, n(at * 0.42 + 5.0) * 0.6 + small * 0.4) * smoothstep(7.0, 1.0, s.x) * 0.75);   // weeds creeping in
		c = mix(c, vec3(0.19, 0.17, 0.075) * (0.85 + small * 0.3), smoothstep(-3.0, 0.5, max(s.x, s.y) + rag) * 0.75);     // thin grass at the side
		c = mix(c, stones, smoothstep(-soft, soft, s.y + rag * 0.45)); c = mix(c, dirt, smoothstep(-soft, soft, s.x + rag * 0.7));
		soak = mix(soak, 0.0, smoothstep(-soft, soft, max(s.x + rag * 0.7, s.y + rag * 0.45))); hold = max(hold, (1.0 - soak) * 0.8);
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
		float hard = max(max(shoulder, on.y), max(on.z, on.w)); rough = mix(1.0, 0.86, hard); soak = min(soak, 1.0 - hard); hold = max(hold, hard);
	}
	if (country && (uv.x <= 0.0 || uv.x >= 1.0)) {
		float k = abs(at.y - road), a = max(px, 0.03);
		c = mix(c, vec3(0.16, 0.13, 0.075), smoothstep(5.4, 3.4, k + (small - 0.5) * 1.4) * 0.6);
		c = mix(c, vec3(0.062, 0.064, 0.068) * (0.9 + small * 0.2), clamp((3.4 - k) / a + 0.5, 0.0, 1.0));
		c = mix(c, vec3(0.6), clamp((0.08 - k) / a + 0.5, 0.0, 1.0) * clamp(0.16 / px, 0.0, 1.0) * step(fract((at.x + 440.0) / 9.0 - 0.25), 0.49));
	}
	ALBEDO = c;
	ROUGHNESS = rough; SPECULAR = mix(0.35, 0.1, step(0.99, rough));
	if (wet > 0.0) {
		// Grass only gets darker. Paving shines, and puddles stand where it dips.
		float dip = n(at * 0.085 + 40.0) * 0.55 + n(at * 0.33 + 2.0) * 0.30 + n(at * 1.3) * 0.15, pool = smoothstep(0.55, 0.66, dip) * hold * wet;
		ALBEDO *= mix(1.0, mix(0.82, 0.68, 1.0 - soak), wet) * (1.0 - pool * 0.22);
		ROUGHNESS = mix(rough, mix(mix(0.90, 0.36, hold), 0.045, pool), wet); SPECULAR = mix(SPECULAR, 0.5, hold * wet);
		float close = clamp(1.0 - px * 9.0, 0.0, 1.0) * rain * hold;
		if (close > 0.0) {      // rings where drops land
			vec2 push = vec2(0.0);
			for (int i = 0; i < 3; i++) { vec2 g = at * 2.2 + float(i) * 13.7, id = floor(g), f = fract(g) - 0.5; float t = fract(TIME * 1.1 + h(id + float(i))), when = floor(TIME * 1.1 + h(id + float(i)));
				vec2 off = (vec2(h(id + when), h(id - when)) - 0.5) * 0.5, d2 = f - off; float r = length(d2), ring = sin((r - t * 0.45) * 60.0) * smoothstep(0.07, 0.0, abs(r - t * 0.45)) * (1.0 - t); push += d2 / max(r, 0.01) * ring; }
			NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(push.x, 0.0, push.y, 0.0)).xyz * close * mix(0.12, 0.35, pool));
		}
	}
}
