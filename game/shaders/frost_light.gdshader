shader_type canvas_item;
// Looks like frost.gdshader, without needing blurred copies of the whole screen. Only the pixels under a panel are worked on.
uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
uniform float body = 0.84;
uniform float gap = 6.5;
uniform float wide = 14.0;		// how far the blur reaches, in pixels
void fragment() {
	vec3 sum = vec3(0.0); float all = 0.0; vec2 s = SCREEN_PIXEL_SIZE * gap;
	for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++) {
		vec2 p = vec2(float(x), float(y)); float w = exp(-dot(p, p) * gap * gap / (2.0 * wide * wide));
		sum += textureLod(screen, SCREEN_UV + p * s, 0.0).rgb * w; all += w;
	}
	COLOR.rgb = mix(sum / all, COLOR.rgb, body);
}
