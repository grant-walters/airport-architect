shader_type spatial;
// Hills and mountains round the airport: fields low down, then woods, then bare rock. Distance and haze do the rest.
global uniform float wet;
global uniform float shade;
global uniform vec2 blown;
global uniform float night;
varying vec3 at;
varying vec3 up;
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float n(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i), h(i + vec2(1, 0)), f.x), mix(h(i + vec2(0, 1)), h(i + vec2(1, 1)), f.x), f.y); }
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; up = NORMAL; }
void fragment() {
	vec2 p = at.xz; float patch_ = n(p / 260.0) * 0.6 + n(p / 90.0) * 0.4, fine = n(p / 21.0), steep = 1.0 - normalize(up).y;
	vec2 f = p / vec2(210.0, 160.0) + n(p / 900.0) * 1.5; float pick = h(floor(f)); vec2 q = abs(fract(f) - 0.5);
	vec3 grass = mix(vec3(0.105, 0.165, 0.055), vec3(0.20, 0.22, 0.085), patch_), field = pick < 0.22 ? vec3(0.36, 0.29, 0.115) : pick < 0.4 ? vec3(0.09, 0.16, 0.05) : pick < 0.52 ? vec3(0.19, 0.14, 0.09) : grass;
	field = mix(field, vec3(0.045, 0.080, 0.032), smoothstep(0.465, 0.485, max(q.x, q.y)));
	vec3 wood = vec3(0.036, 0.070, 0.030) * (0.7 + fine * 0.7), rock = mix(vec3(0.17, 0.165, 0.16), vec3(0.27, 0.25, 0.23), fine);
	vec3 c = mix(field, grass, smoothstep(18.0, 55.0, at.y + patch_ * 20.0));
	c = mix(c, wood, max(smoothstep(0.52, 0.60, patch_ + fine * 0.10) * step(2.0, at.y), smoothstep(70.0, 150.0, at.y + (patch_ - 0.5) * 120.0)));
	c = mix(c, rock, smoothstep(270.0, 380.0, at.y + (fine - 0.5) * 80.0 + steep * 120.0));
	c = mix(c, vec3(0.80, 0.84, 0.90), smoothstep(420.0, 480.0, at.y + (patch_ - 0.5) * 120.0 - steep * 160.0) * 0.85);
	ALBEDO = c * mix(1.0, 0.8, wet); ROUGHNESS = 1.0; SPECULAR = 0.1;
	// Shadows of clouds drift over the land
	if (shade > 0.01) { vec2 q = at.xz * 0.0042 - blown * 0.0032; float s = n(q) * 0.62 + n(q * 2.3 + 5.0) * 0.28 + n(q * 5.1) * 0.10; ALBEDO *= 1.0 - smoothstep(0.50, 0.66, s) * shade; }
}
