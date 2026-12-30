shader_type spatial;
varying vec2 at;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz; }
void fragment() {
	float big = n(at * 0.012) * 0.6 + n(at * 0.05) * 0.4, small = n(at * 0.9);
	float mow = smoothstep(0.45, 0.55, fract(at.y / 18.0)) * 0.05;
	ALBEDO = mix(vec3(0.10, 0.17, 0.055), vec3(0.20, 0.23, 0.085), big) * (0.85 + small * 0.2 + mow);
	ROUGHNESS = 1.0; SPECULAR = 0.1;
}
