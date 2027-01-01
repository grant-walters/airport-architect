// Where the roofs are, from Weather.cs. The map holds 1 under a roof, 0.25 on open ground known to be hard, and 0 where nothing is known.
uniform sampler2D shelter : filter_nearest, repeat_disable, hint_default_black;
uniform vec2 shelter_from = vec2(0.0);
uniform vec2 shelter_size = vec2(1.0);
uniform float unroofed = 1.0;      // 1 while the roofs are hidden, 0 while they are drawn
float shelter_at(vec2 p) { vec2 s = (p - shelter_from) / shelter_size; return s.x > 0.0 && s.y > 0.0 && s.x < 1.0 && s.y < 1.0 ? textureLod(shelter, s, 0.0).r : 0.0; }
bool roofed(vec2 p) { return shelter_at(p) > 0.5; }
// How much of what falls or drifts in front of a point is drawn: nothing over a room that is shown without its roof. The point is
// in view space, and is moved a little toward the camera so that the outside of a wall counts as outdoors.
float open_air(vec3 v, mat4 to_world) {
	vec3 b = (to_world * vec4(v * (1.0 - 0.3 / max(length(v), 1.0)), 1.0)).xyz;
	return b.y < 5.0 && roofed(b.xz) ? 1.0 - unroofed : 1.0;
}
