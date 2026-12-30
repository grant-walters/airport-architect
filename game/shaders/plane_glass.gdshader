shader_type spatial;
// Plane windows. Dark glass by day. At night the cabin glows, with some blinds down.
global uniform float night;
uniform float lights_on = 1.0;
void fragment() {
	bool cabin = UV2.x > 0.5;
	float r = fract(sin(UV.x * 12.9898) * 43758.5453);
	ALBEDO = vec3(0.012, 0.016, 0.022);
	ROUGHNESS = 0.06;
	METALLIC = 0.2;
	float lit = cabin ? (r < 0.2 ? 0.05 : 0.55 + r * 0.6) : 0.05;
	EMISSION = (cabin ? vec3(1.0, 0.76, 0.46) : vec3(0.55, 0.75, 1.0)) * lit * smoothstep(0.15, 0.7, night) * lights_on * 1.5;
}
