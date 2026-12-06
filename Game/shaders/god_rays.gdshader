shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 ray_color : source_color = vec3(0.42, 0.92, 0.78);
uniform float intensity : hint_range(0.0, 2.0) = 0.24;
uniform float tier_index = 1.0;

void fragment() {
	// Horizontal soft beam profile (UV.x = 0..1 across shaft width)
	float edge_x = abs(UV.x - 0.5) * 2.0;
	float radial = pow(clamp(1.0 - edge_x, 0.0, 1.0), 2.2);

	// Vertical fade: fades softly at both sky top (UV.y = 0) and ground foot (UV.y = 1)
	float fade_top = smoothstep(0.0, 0.28, UV.y);
	float fade_bot = smoothstep(1.0, 0.52, UV.y);

	// Subtle animated parallel caustic/sunbeam striations
	float s1 = 0.5 + 0.5 * sin(UV.x * 14.0 + UV.y * 2.2 - TIME * 0.55 + tier_index * 1.7);
	float s2 = 0.5 + 0.5 * sin(UV.x * 23.0 - UV.y * 3.1 + TIME * 0.38);
	float shimmer = 0.65 + 0.35 * (s1 * 0.6 + s2 * 0.4);

	float beam = radial * fade_top * fade_bot * shimmer * intensity;
	ALBEDO = ray_color * beam;
	ALPHA = clamp(beam, 0.0, 0.55);
}
