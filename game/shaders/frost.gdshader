shader_type canvas_item;
// Frosted glass: a panel lets a blurred version of what is behind it shine through.
uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform float body = 0.84;
void fragment() {
	vec3 sum = vec3(0.0); vec2 s = SCREEN_PIXEL_SIZE * 9.0;
	for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) sum += textureLod(screen, SCREEN_UV + vec2(float(x), float(y)) * s, 3.5).rgb;
	COLOR.rgb = mix(sum / 9.0, COLOR.rgb, body);
}
