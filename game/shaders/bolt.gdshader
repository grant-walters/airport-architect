shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
// A lightning bolt. UV.x runs across it. UV.y is 1 on the bright core and 0 on the glow round it. COLOR.a is how strong the branch is.
global uniform float rain;
global uniform float mist;
uniform float light = 0.0;
void fragment() { float k = max(0.0, 1.0 - abs(UV.x * 2.0 - 1.0)); k = UV.y > 0.5 ? smoothstep(0.0, 0.6, k) * 2.6 : k * k * k * 0.16; ALBEDO = vec3(0.72, 0.80, 1.0) * k * COLOR.a * light * (1.0 - mist * 0.7); }
