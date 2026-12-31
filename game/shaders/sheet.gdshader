shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
// One smooth outline on the ground round one or two rectangles, for areas that are being dragged out.
uniform vec4 a;                 // left, top, right, bottom, in metres
uniform vec4 b;                 // a second leg, joined to the first. The same as a when there is none
uniform vec4 tint : source_color = vec4(0.4, 0.95, 0.65, 1.0);
uniform vec2 origin;
uniform float cell = 9.0;
uniform float fill = 0.2;
uniform float fade = 1.0;
uniform float flash = 0.0;      // brightens everything
uniform vec3 wave;              // where a ring starts, and how far it has run. Below zero for none
varying vec3 at;
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
float box(vec2 p, vec4 r, float soft) {
	vec2 h = max((r.zw - r.xy) * 0.5, vec2(0.01)); soft = min(soft, min(h.x, h.y));
	vec2 q = abs(p - (r.xy + r.zw) * 0.5) - h + soft;
	return length(max(q, vec2(0.0))) + min(max(q.x, q.y), 0.0) - soft;
}
void fragment() {
	vec2 p = at.xz;
	float soft = cell * 0.14, d = min(box(p, a, soft), box(p, b, soft));
	float px = max(length(vec2(dFdx(d), dFdy(d))), 0.0005);
	float in_ = 1.0 - smoothstep(-px * 0.5, px * 0.5, d);
	float edge = 1.0 - smoothstep(px * 1.1, px * 2.1, abs(d + px * 1.1));
	vec2 g = (p - origin) / cell, w = max(fwidth(g), vec2(1e-5)), l = abs(fract(g - 0.5) - 0.5);
	vec2 k = 1.0 - smoothstep(vec2(0.004), vec2(0.004) + w * 1.3, l);
	float lines = max(k.x, k.y) * (1.0 - smoothstep(0.12, 0.4, max(w.x, w.y)));
	float ring = wave.z < 0.0 ? 0.0 : exp(-pow(abs(distance(p, wave.xy) - wave.z) / (cell * 0.75), 2.0));
	float body = in_ * (fill * (0.75 + 0.9 * exp(d / (cell * 0.45))) + lines * fill * 0.7 + ring * 0.4 + flash * 0.45);
	float glow = (1.0 - in_) * exp(-max(d, 0.0) / (cell * 0.10)) * 0.32 * (0.4 + fill * 3.0);
	ALBEDO = mix(tint.rgb, vec3(1.0), clamp(edge * 0.55 + (ring * 0.5 + flash * 0.5) * in_, 0.0, 1.0));
	ALPHA = clamp(max(edge * 0.95, body + glow), 0.0, 1.0) * fade * tint.a;
}
