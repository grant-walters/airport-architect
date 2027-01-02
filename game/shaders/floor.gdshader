shader_type spatial;
// Terminal floors. COLOR.a picks the pattern: 1 stone tiles, 0.8 wood, 0.6 carpet, 0.3 outdoor paving, 0.1 bare concrete. Lines fade out before they can shimmer.
uniform sampler2D mirror : filter_linear, repeat_disable;
uniform float mirror_on = 0.0;
global uniform float wet;      // only the paving outside gets wet
varying vec3 at;
varying flat float kind;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
float line(float x, float size, float width) {
	float d = abs(fract(x / size + 0.5) - 0.5) * size, w = fwidth(x);
	return (1.0 - smoothstep(width, width + w, d)) * clamp(width * 2.5 / w, 0.0, 1.0);
}
vec3 to_linear(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; kind = COLOR.a; COLOR.rgb = to_linear(COLOR.rgb); }
void fragment() {
	vec3 c = COLOR.rgb;
	float px = max(fwidth(at.x), fwidth(at.z));
	SPECULAR = 0.4;
	if (kind > 0.9) {
		float speck = n(at.xz * 28.0) * n(at.xz * 17.0 + 5.0), shade = h(floor(at.xz / 1.5));
		c *= 0.95 + shade * 0.07 - speck * 0.16 * clamp(1.0 - px * 14.0, 0.0, 1.0);
		c *= 1.0 - max(line(at.x, 1.5, 0.012), line(at.z, 1.5, 0.012)) * 0.35;
		ROUGHNESS = 0.32 + shade * 0.08;
	} else if (kind > 0.7) {
		// boards of different lengths, each with its own shade and grain
		float row = floor(at.z / 0.22), along = at.x + h(vec2(row, 3.0)) * 2.4, board = h(vec2(row, floor(along / 2.4)));
		float grain = n(vec2(at.x * 3.0 + board * 40.0, at.z * 70.0));
		c *= 0.80 + board * 0.32 + (grain - 0.5) * 0.22 * clamp(1.0 - px * 20.0, 0.0, 1.0);
		c *= 1.0 - max(line(at.z, 0.22, 0.006), line(along, 2.4, 0.006)) * 0.5;
		ROUGHNESS = 0.42 + board * 0.1;
	} else if (kind > 0.45) {
		// long soft waves, like airport carpet
		float w = sin(at.x * 1.3 + sin(at.z * 0.9) * 1.6) * 0.5 + 0.5;
		c *= 0.86 + smoothstep(0.35, 0.65, w) * 0.16 + (n(at.xz * 60.0) - 0.5) * 0.14 * clamp(1.0 - px * 25.0, 0.0, 1.0);
		c = mix(c, vec3(0.62, 0.34, 0.12), line(at.z + sin(at.x * 1.3) * 0.25, 4.0, 0.05) * 0.55);
		ROUGHNESS = 0.95;
	} else if (kind < 0.2) {
		c *= 0.86 + n(at.xz * 0.9) * 0.14 + (n(at.xz * 7.0) - 0.5) * 0.08;
		c *= 1.0 - max(line(at.x, 3.0, 0.02), line(at.z, 3.0, 0.02)) * 0.3; ROUGHNESS = 0.85;
	} else {
		c *= 0.93 + h(floor(at.xz)) * 0.1;
		c *= 1.0 - max(line(at.x, 1.0, 0.012), line(at.z, 1.0, 0.012)) * 0.4;
		float dip = smoothstep(0.52, 0.60, n(at.xz * 0.45) * 0.7 + n(at.xz * 1.7) * 0.3);
		c *= 1.0 - wet * (0.35 + dip * 0.12); ROUGHNESS = mix(0.9, mix(0.38, 0.06, dip), wet);
		if (mirror_on > 0.0) { float graze = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0), k = mix(mix(0.12, 0.6, graze), mix(0.32, 0.9, graze), dip) * wet; vec2 q = vec2(1.0 - SCREEN_UV.x, SCREEN_UV.y); vec3 m = vec3(0.0); for (int i = 0; i < 5; i++) m += texture(mirror, q + vec2(0.0, (float(i) - 1.5) * 0.009 * (1.0 - dip))).rgb; EMISSION = m / 5.0 * k; c *= 1.0 - k * 0.85; SPECULAR = 0.2; }
	}
	ALBEDO = c;
}
