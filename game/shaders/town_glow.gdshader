shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// The light of the town in the air above it at night.
global uniform float night;
global uniform float mist;
global uniform float rain;
uniform float strength = 0.3;
void vertex() { UV = VERTEX.xy * vec2(1.0, 2.0); }
void fragment() { vec2 p = UV; float k = pow(max(0.0, 1.0 - length(p)), 2.0); ALBEDO = vec3(1.0, 0.62, 0.34) * k * strength * night * (1.0 - mist * 0.6) * (1.0 - rain * 0.55); }
