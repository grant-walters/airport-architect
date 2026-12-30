shader_type spatial;
// One mesh for every person. UV.x says which body part a vertex belongs to, UV.y how far it swings.
// INSTANCE_CUSTOM: x = step phase, y = walking amount, z = personal variation, w = 0 standing, 1 sitting, +2 with a suitcase.
varying vec3 tint;

vec3 skin(float r) { return mix(vec3(0.24, 0.13, 0.08), vec3(0.86, 0.62, 0.48), smoothstep(0.0, 1.0, r)); }

void vertex() {
	int part = int(UV.x + 0.5);
	float phase = INSTANCE_CUSTOM.x, walk = INSTANCE_CUSTOM.y, r = INSTANCE_CUSTOM.z;
	bool bag = INSTANCE_CUSTOM.w > 1.5;
	bool sit = mod(INSTANCE_CUSTOM.w, 2.0) > 0.5;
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
	}
	if (sit && part != 5) VERTEX.y -= 0.38;
	else VERTEX.y += abs(cos(phase)) * 0.035 * walk;
	if (part == 0 || part == 3) tint = COLOR.rgb;
	else if (part == 1) tint = skin(r2);
	else if (part == 2) tint = mix(vec3(0.05, 0.06, 0.09), vec3(0.33, 0.29, 0.24), r3 * r3);
	else if (part == 4) tint = mix(vec3(0.02, 0.015, 0.01), vec3(0.42, 0.27, 0.12), r * r);
	else tint = mix(vec3(0.05, 0.07, 0.1), vec3(0.6, 0.15, 0.12), r3);
}

void fragment() {
	ALBEDO = tint;
	ROUGHNESS = 0.85;
}
