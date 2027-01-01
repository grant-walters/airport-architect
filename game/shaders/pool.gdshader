shader_type spatial;
render_mode unshaded, blend_mul, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// Light that a lamp throws on the ground. It multiplies what is there, so grass stays grass and paint stays paint, only brighter.
// COLOR.rgb is the light, COLOR.a its strength. INSTANCE_CUSTOM.x: 0 round, 1 a headlight's fan that starts at the near edge.
global uniform float night;
global uniform float wet;
varying flat float fan;
void vertex() { fan = INSTANCE_CUSTOM.x; }
void fragment() {
	vec2 p = UV * 2.0 - 1.0; float k;
	if (fan > 0.5) { float along = 1.0 - UV.y; k = smoothstep(0.0, 0.10, along) * pow(max(0.0, 1.0 - along), 1.4) * smoothstep(1.0, 0.25, abs(p.x) / (0.16 + along * 0.84)) * 1.7; }
	else { float r = length(p); k = pow(max(0.0, 1.0 - r), 1.7); }
	ALBEDO = vec3(1.0) + COLOR.rgb * (COLOR.a * k * night * (3.0 - wet * 1.7));
}
