shader_type sky;
// Sky for any hour: two-color gradient, glow round the sun, thin clouds, stars and a moon.
uniform vec3 top : source_color;
uniform vec3 horizon : source_color;
uniform vec3 glow : source_color;
uniform vec3 ground : source_color;
uniform vec3 sun_dir;
uniform vec3 moon_dir;
uniform float stars = 0.0;
uniform float clouds = 0.45;
uniform vec3 cloud_lit : source_color;
uniform vec3 cloud_dark : source_color;
uniform float drift = 0.0;
uniform float cover = 0.0;      // 1 = one grey lid of cloud
uniform float storm = 0.0;      // heavy, torn thunderclouds
uniform vec3 flash_from = vec3(0.0, 1.0, 0.0);
uniform float flash = 0.0;
global uniform vec2 blown;

float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 5; i++) { s += a * n(p); p = p * 2.07 + 11.3; a *= 0.5; } return s; }

void sky() {
	vec3 d = EYEDIR;
	float up = max(d.y, 0.0);
	vec3 c = mix(horizon, top, 1.0 - pow(1.0 - up, 3.2));
	float s = max(dot(d, sun_dir), 0.0);
	c += glow * (pow(s, 6.0) * 0.35 * (1.0 - up) + pow(s, 48.0) * 0.6);
	c += glow * smoothstep(0.99965, 0.9998, s) * 14.0 * step(0.0, d.y);
	if (stars > 0.001 && d.y > 0.0) {
		vec2 g = vec2(atan(d.x, d.z) * 90.0, d.y * 110.0);
		vec2 cell = floor(g);
		float r = h(cell);
		vec2 off = vec2(h(cell + 3.1), h(cell + 7.7)) * 0.7 + 0.15;
		c += vec3(0.8, 0.88, 1.0) * step(0.955, r) * smoothstep(0.16, 0.0, length(fract(g) - off)) * stars * (r - 0.94) * 14.0 * smoothstep(0.0, 0.25, d.y);
		float m = dot(d, moon_dir);
		c += vec3(0.85, 0.9, 1.0) * (smoothstep(0.99984, 0.9999, m) * 1.4 + pow(max(m, 0.0), 400.0) * 0.12) * stars;
	}
	if (d.y > 0.01 && clouds > 0.0) {
		vec2 p = d.xz / (d.y + 0.12) * 0.9 + vec2(drift, drift * 0.4) - blown * 0.0011;
		float f = fbm(p), thick = smoothstep(1.0 - clouds, 1.25 - clouds, f + 0.12);
		vec3 cl = mix(cloud_lit, cloud_dark, smoothstep(0.5, 0.95, f)) + glow * pow(s, 8.0) * 0.5;
		c = mix(c, cl * mix(1.0, 0.86 + f * 0.28, cover), max(thick, cover * 0.75) * smoothstep(0.01, 0.22, d.y) * mix(0.8, 0.96, cover));
	}
	if (storm > 0.0 && d.y > -0.02) {
		vec2 p = d.xz / (max(d.y, 0.0) + 0.16) * 0.75 - blown * 0.0016; float a = fbm(p + fbm(p * 1.7) * 0.8), low = smoothstep(0.30, 0.0, d.y);
		c *= mix(1.0, mix(0.42, 1.12, smoothstep(0.28, 0.72, a)) * mix(1.0, 0.80, low), storm * smoothstep(-0.02, 0.10, d.y));
	}
	if (flash > 0.0) {      // lightning lights the clouds from inside
		vec2 p = d.xz / (max(d.y, 0.0) + 0.16) * 0.75 - blown * 0.0016; float a = fbm(p + fbm(p * 1.7) * 0.8), near = pow(max(dot(normalize(vec3(d.x, d.y * 0.6, d.z)), normalize(vec3(flash_from.x, 0.12, flash_from.z))), 0.0), 9.0);
		c += vec3(0.62, 0.70, 0.95) * flash * (0.05 + near * smoothstep(0.25, 0.75, a) * 0.85) * smoothstep(-0.05, 0.03, d.y);
	}
	if (d.y < 0.0) c = mix(horizon, ground, smoothstep(0.0, -0.12, d.y));
	COLOR = c;
}
