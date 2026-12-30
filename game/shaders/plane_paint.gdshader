shader_type spatial;
// Painted parts of every plane. One material per airline and plane type.
// UV is the place on that part, UV2.x says which part: 0 body, 1 fin, 2 engine, 3 winglet, 4 belly.
uniform sampler2D body_art : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D tail_art : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D title_art : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_transparent;
uniform vec3 nacelle : source_color = vec3(1.0);
uniform vec3 winglet : source_color = vec3(1.0);
uniform vec3 belly : source_color = vec3(1.0);
uniform vec3 wing : source_color = vec3(1.0);
uniform vec4 title;          // center along, center up, half length, half height, all as shares of the body
global uniform float night;
varying float side;

void vertex() { side = VERTEX.x; }

void fragment() {
	int part = int(UV2.x + 0.5);
	vec3 c;
	if (part == 0) {
		c = texture(body_art, vec2(UV.x, 1.0 - UV.y)).rgb;
		if (title.z > 0.0) {
			vec2 t = vec2((UV.x - title.x) / title.z, (UV.y - title.y) / title.w);
			// The nose is on the left when you look at the left side, so the right side is turned round.
			if (side > 0.0) t.x = -t.x;
			vec2 dx = dFdx(t) * 0.5, dy = dFdy(t) * 0.5;
			if (abs(t.x) < 1.0 && abs(t.y) < 1.0) {
				vec4 n = textureGrad(title_art, vec2(t.x, -t.y) * 0.5 + 0.5, vec2(dx.x, -dx.y), vec2(dy.x, -dy.y));
				c = mix(c, n.rgb, min(1.0, n.a * 1.4));
			}
		}
	} else if (part == 1) c = texture(tail_art, vec2(UV.x, 1.0 - UV.y)).rgb;
	else if (part == 2) c = nacelle;
	else if (part == 3) c = UV2.y > 0.25 ? mix(wing, winglet, smoothstep(0.86, 0.865, UV.x)) : winglet;
	else c = belly;
	ALBEDO = c * 0.92;
	ROUGHNESS = 0.3;
	SPECULAR = 0.5;
	if (part == 1) EMISSION = c * 0.22 * night;      // lamps on the tailplane light the airline's logo
	CLEARCOAT = 0.35;
	CLEARCOAT_ROUGHNESS = 0.12;
}
