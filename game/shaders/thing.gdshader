shader_type spatial;
// Vehicles, cars and furniture. UV.x says what a surface is: 0 plain, 1 painted in the owner's color, 2 lit, 3 glass, 4 lamp for the dark,
// 5 leaves and cloth that move in the wind (UV.y says how far), 6 a window with someone home at night,
// 7 grass, which moves too and is lit like the ground it stands on.
// INSTANCE_CUSTOM: rgb = paint, a = 1 in use, 0.6 parked with lamps off, 0 closed.
global uniform float night;
uniform bool solo = false;      // drawn by itself instead of in a batch, so INSTANCE_CUSTOM is empty
varying flat vec4 own;
varying vec3 spot;
float h(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
void vertex() {
	own = solo ? vec4(1.0) : INSTANCE_CUSTOM;
	spot = VERTEX;
	if (UV.x > 6.5) NORMAL = vec3(0.0, 1.0, 0.0);
	if (UV.x > 4.5 && (UV.x < 5.5 || UV.x > 6.5)) {
		vec2 w = MODEL_MATRIX[3].xz * 0.05; float gust = 0.6 + 0.4 * sin(TIME * 0.7 + w.x);
		VERTEX.x += (sin(TIME * 1.9 + w.x * 7.0 + VERTEX.y) * 0.6 + sin(TIME * 4.3 + w.y * 9.0 + VERTEX.x * 2.0) * 0.25) * UV.y * 0.22 * gust;
		VERTEX.z += sin(TIME * 2.3 + w.y * 5.0 + VERTEX.x * 1.5) * UV.y * 0.14 * gust;
	}
}
void fragment() {
	int kind = int(UV.x + 0.5);
	vec3 c = COLOR.rgb;
	METALLIC = UV2.x;
	ROUGHNESS = UV2.y;
	if (kind == 1) c *= own.rgb;
	else if (kind == 2) { EMISSION = c * mix(0.02, mix(0.85, 1.25, night), own.a); c *= 0.2; }
	else if (kind == 3) { ROUGHNESS = 0.08; METALLIC = 0.25; }
	else if (kind == 4) EMISSION = c * mix(0.05, 2.2, night) * step(0.8, own.a);
	else if (kind == 5) {      // broken up into leaves when seen from close by
		c *= own.rgb; vec3 p = spot * 5.0; float px = length(fwidth(p));
		c *= 1.0 + (h(floor(p)) - 0.5) * 0.45 * clamp(1.5 - px, 0.0, 1.0); SPECULAR = 0.2;
	}
	else if (kind == 7) { c *= own.rgb; SPECULAR = 0.1; NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz); }
	else if (kind == 6) { ROUGHNESS = 0.1; METALLIC = 0.25; EMISSION = vec3(1.0, 0.62, 0.28) * 0.9 * night * step(0.5, own.a); }
	ALBEDO = c * mix(0.45, 1.0, step(0.5, own.a));
}
