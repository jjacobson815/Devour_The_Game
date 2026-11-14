shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 membrane_color : source_color = vec4(0.28, 0.85, 1.0, 0.85);
uniform vec4 core_color : source_color = vec4(0.10, 0.32, 0.55, 0.35);
uniform float wobble_speed = 2.2;
uniform float wobble_amp = 0.08;
uniform float pseudopod_lobes = 5.0;
uniform vec2 pull_dir = vec2(1.0, 0.0);
uniform float pull_strength : hint_range(0.0, 1.5) = 0.0;
uniform float edible_mix : hint_range(0.0, 1.0) = 0.0;
uniform float hit_flash : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float siphon_tip = 0.0;

	// Building spaghettification siphon toward gravitational pull_dir
	if (pull_strength > 0.001) {
		float ps = clamp(pull_strength, 0.0, 1.5);
		float along = dot(p, pull_dir);
		vec2 perp = p - pull_dir * along;
		float forward = max(along, 0.0);
		siphon_tip = smoothstep(0.15, 0.95, forward) * clamp(ps, 0.0, 1.0);

		// Elongate toward singularity and pinch perpendicular width into a siphon neck
		float stretch = 1.0 + ps * (0.35 + 0.55 * forward);
		float pinch = 1.0 + ps * (0.20 + 0.85 * forward * forward);
		p = pull_dir * (along / stretch) + perp * pinch;
	}

	float r = length(p);
	float ang = atan(p.y, p.x);
	float t = TIME * wobble_speed + seed * 6.28318;

	// Multi-harmonic pseudopod boundary
	float lobe1 = sin(ang * pseudopod_lobes + t) * wobble_amp;
	float lobe2 = cos(ang * (pseudopod_lobes - 2.0) - t * 0.73) * (wobble_amp * 0.65);
	float lobe3 = sin(ang * (pseudopod_lobes + 3.0) + t * 1.37) * (wobble_amp * 0.35);
	float boundary = 0.76 + lobe1 + lobe2 + lobe3;

	float edge_dist = boundary - r;
	if (edge_dist < -0.04) {
		discard;
	}

	float body_mask = smoothstep(-0.03, 0.04, edge_dist);
	float rim = smoothstep(0.18, 0.0, abs(edge_dist)) * body_mask;
	float inner_glow = smoothstep(boundary, 0.0, r) * 0.55;

	// Bioluminescent tidal stream streaks along the siphon neck
	float stream_wave = 0.5 + 0.5 * sin(dot(p, pull_dir) * 16.0 - TIME * 12.0 + seed * 6.28318);
	float siphon_glow = siphon_tip * (0.45 + 0.55 * stream_wave) * body_mask;

	vec3 base_col = mix(core_color.rgb, membrane_color.rgb, clamp(rim * 1.15 + inner_glow * 0.4, 0.0, 1.0));
	base_col = mix(base_col, vec3(0.45, 1.0, 0.92), siphon_glow * 0.75);
	// Edible highlight shifts toward bright bioluminescent mint-green
	base_col = mix(base_col, vec3(0.25, 1.0, 0.62), edible_mix * 0.45);
	base_col = mix(base_col, vec3(1.0, 0.95, 0.9), hit_flash * 0.75);

	float alpha = mix(core_color.a, membrane_color.a, max(rim, siphon_glow * 0.8)) * body_mask * layer_alpha;
	ALBEDO = base_col * (1.0 + rim * 0.9 + siphon_glow * 1.1 + hit_flash * 0.8);
	ALPHA = clamp(alpha, 0.0, 1.0);
}
