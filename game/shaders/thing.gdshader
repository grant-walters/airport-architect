shader_type spatial;
// Vehicles, cars and furniture. UV.x says what a surface is: 0 plain, 1 painted in the owner's color, 2 lit, 3 glass, 4 lamp for the dark.
// INSTANCE_CUSTOM: rgb = paint, a = 1 in use, 0.6 parked with lamps off, 0 closed.
global uniform float night;
varying flat vec4 own;
void vertex() { own = INSTANCE_CUSTOM; }
void fragment() {
	int kind = int(UV.x + 0.5);
	vec3 c = COLOR.rgb;
	METALLIC = UV2.x;
	ROUGHNESS = UV2.y;
	if (kind == 1) c *= own.rgb;
	else if (kind == 2) { EMISSION = c * mix(0.02, mix(0.85, 1.25, night), own.a); c *= 0.2; }
	else if (kind == 3) { ROUGHNESS = 0.08; METALLIC = 0.25; }
	else if (kind == 4) EMISSION = c * mix(0.05, 2.2, night) * step(0.8, own.a);
	ALBEDO = c * mix(0.45, 1.0, step(0.5, own.a));
}
