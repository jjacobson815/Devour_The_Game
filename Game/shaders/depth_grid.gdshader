shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// Multi-tier cosmic / bioluminescent depth grid. One quad per scale-tier layer; tier_color and grid_scale
// change per layer so receding tiers read as distinct depth strata.
uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 base_color : source_color = vec3(0.01, 0.02, 0.04);
uniform float grid_scale = 40.0;
uniform float line_width : hint_range(0.001, 0.2) = 0.03;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float glow = 1.0;
uniform vec2 focus = vec2(0.0); // world-space camera focus for parallax drift

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	vec2 p = (UV - vec2(0.5)) * 4000.0 + focus; // world units (expanded for isometric frustum)
	vec2 g = p / grid_scale;
	vec2 f = abs(fract(g) - 0.5);
	float line = 1.0 - smoothstep(0.5 - line_width, 0.5, max(f.x, f.y));
	// Bioluminescent plankton motes: hashed cells pulsing at different phases.
	vec2 cell = floor(g * 0.5);
	float h = hash(cell);
	vec2 local = fract(g * 0.5) - 0.5;
	float mote = smoothstep(0.12, 0.0, length(local + (vec2(hash(cell + 7.0), hash(cell + 13.0)) - 0.5) * 0.6));
	mote *= step(0.82, h) * (0.5 + 0.5 * sin(TIME * (0.6 + h * 2.0) + h * 40.0));
	vec3 col = base_color + tier_color * (line * 0.18 + mote * 0.9) * glow;
	ALBEDO = col;
	ALPHA = layer_alpha;
}
