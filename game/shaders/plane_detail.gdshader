shader_type spatial;
// Unpainted parts: wings, wheels, fans, gaps. Color comes with the model, UV2 holds metal and roughness.
void fragment() {
	ALBEDO = COLOR.rgb;
	METALLIC = UV2.x;
	ROUGHNESS = UV2.y;
}
