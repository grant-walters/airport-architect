shader_type spatial;
// One mesh for every person. UV.x says which body part a vertex belongs to, UV.y how far it swings.
// The game sends each person once a simulation step, and this fills in the frames between.
// COLOR.rgb = shirt. COLOR.a = personal variation in thousandths, +1000 when sitting, +2000 with a suitcase, +4000 in a hard hat.
// INSTANCE_CUSTOM: x = step phase when sent, y = walking speed, zw = how far back they were a step ago.
uniform float back = 0.0;    // 1 = show where they were a step ago, 0 = where they are now
uniform float since = 0.0;   // simulated seconds since they were sent
uniform bool detailed = false;           // which of the two figures this is
uniform vec3 eye = vec3(0.0);
uniform float detail_distance = 70.0;
global uniform float rain;
uniform sampler2D shelter : filter_nearest, repeat_disable, hint_default_black;      // where there is a roof, from Weather.cs
uniform vec2 shelter_size = vec2(1.0);
varying vec3 tint;

vec3 skin(float r) { return mix(vec3(0.24, 0.13, 0.08), vec3(0.86, 0.62, 0.48), smoothstep(0.0, 1.0, r)); }

void vertex() {
	int part = int(UV.x + 0.5);
	int packed = int(COLOR.a + 0.5);
	float phase = INSTANCE_CUSTOM.x + INSTANCE_CUSTOM.y * 4.2 * since, walk = min(1.0, INSTANCE_CUSTOM.y / 1.4), r = float(packed % 1000) / 1000.0;
	bool bag = packed / 2000 % 2 == 1, hat = packed >= 4000;
	if (hat && part == 4) { VERTEX.xz *= 1.3; VERTEX.y = 1.665 + (VERTEX.y - 1.6) * 0.95; }
	bool sit = packed / 1000 % 2 == 1;
	float r2 = fract(r * 7.13), r3 = fract(r * 17.7);
	if (part == 2) {          // legs swing from the hip
		float a = sin(phase) * UV.y * 0.55 * walk;
		float len = 0.86 - VERTEX.y;
		if (sit) { VERTEX.z -= len * 0.75; VERTEX.y = mix(0.86, VERTEX.y, 0.45); }
		else { VERTEX.z += sin(a) * len; VERTEX.y += (1.0 - cos(a)) * len; }
	} else if (part == 3) {   // arms swing the other way
		float a = -sin(phase) * UV.y * 0.5 * walk;
		VERTEX.z += sin(a) * (1.4 - VERTEX.y);
	} else if (part == 5) {   // suitcase, folded away when not needed
		if (!bag) VERTEX = vec3(0.0, 0.9, 0.0);
	} else if (part == 6) {   // umbrella: most people have one up while it rains on them
		vec2 at = MODEL_MATRIX[3].xz / shelter_size; bool dry = at.x > 0.0 && at.y > 0.0 && at.x < 1.0 && at.y < 1.0 && textureLod(shelter, at, 0.0).r > 0.5;
		float open = smoothstep(0.12, 0.3, rain - fract(r * 41.3) * 0.12);
		if (dry || hat || fract(r * 23.1) > 0.8 || open <= 0.0) VERTEX = vec3(0.0, 0.9, 0.0);
		else VERTEX.xz = mix(vec2(0.2, -0.12), VERTEX.xz, open);
	}
	if (sit && part != 5) VERTEX.y -= 0.38;
	else VERTEX.y += abs(cos(phase)) * 0.035 * walk;
	// The step back is in world space, so turn and scale it into the person's own.
	mat3 own = mat3(MODEL_MATRIX);
	VERTEX += vec3(INSTANCE_CUSTOM.z, 0.0, INSTANCE_CUSTOM.w) * own * back / dot(own[0], own[0]);
	// People near the line between the two figures are sent as both. Fold away the one that isn't wanted.
	vec3 off = vec3(MODEL_MATRIX[3].x - eye.x, eye.y, MODEL_MATRIX[3].z - eye.z);
	if ((dot(off, off) < detail_distance * detail_distance) != detailed) VERTEX = vec3(0.0);
	if (part == 0 || part == 3) tint = COLOR.rgb;
	else if (part == 1) tint = skin(r2);
	else if (part == 2) tint = mix(vec3(0.05, 0.06, 0.09), vec3(0.33, 0.29, 0.24), r3 * r3);
	else if (part == 4 && hat) tint = r3 > 0.3 ? vec3(0.85, 0.52, 0.03) : vec3(0.80);
	else if (part == 4) tint = mix(vec3(0.02, 0.015, 0.01), vec3(0.42, 0.27, 0.12), r * r);
	else if (part == 6) { float u = fract(r * 11.9); tint = VERTEX.y < 1.7 ? vec3(0.1) : u < 0.42 ? vec3(0.025, 0.03, 0.04) : u < 0.55 ? vec3(0.03, 0.07, 0.17) : u < 0.67 ? vec3(0.42, 0.04, 0.04) : u < 0.78 ? vec3(0.62, 0.42, 0.05) : u < 0.89 ? vec3(0.04, 0.22, 0.2) : vec3(0.62, 0.62, 0.58); }
	else tint = mix(vec3(0.05, 0.07, 0.1), vec3(0.6, 0.15, 0.12), r3);
}

void fragment() {
	ALBEDO = tint;
	ROUGHNESS = mix(0.85, 0.5, rain);
}
