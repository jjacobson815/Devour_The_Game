shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// mode = 0.0: segmented translucent rotifer body; mode = 1.0: spinning anterior cilia crown
uniform float mode = 0.0;
uniform vec4 primary_color : source_color = vec4(0.25, 0.95, 0.85, 0.9);
uniform vec4 core_color : source_color = vec4(0.15, 0.75, 0.45, 0.45);
uniform float spin_speed = 6.0;
uniform vec2 pull_dir = vec2(1.0, 0.0);
uniform float pull_strength : hint_range(0.0, 1.5) = 0.0;
uniform float edible_mix : hint_range(0.0, 1.0) = 0.0;
uniform float hit_flash : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float siphon_tip = 0.0;

	if (pull_strength > 0.001) {
		float ps = clamp(pull_strength, 0.0, 1.5);
		float along = dot(p, pull_dir);
		vec2 perp = p - pull_dir * along;
		float forward = max(along, 0.0);
		siphon_tip = smoothstep(0.15, 0.95, forward) * clamp(ps, 0.0, 1.0);

		float stretch = 1.0 + ps * (0.30 + 0.50 * forward);
		float pinch = 1.0 + ps * (0.18 + 0.80 * forward * forward);
		p = pull_dir * (along / stretch) + perp * pinch;
	}

	vec3 col = primary_color.rgb;
	float alpha = 0.0;
	float body_mask = 1.0;

	if (mode > 0.5) {
		// Spinning cilia crown ring
		float r = length(p);
		float ang = atan(p.y, p.x) + TIME * spin_speed + seed * 6.28318;
		float ring = smoothstep(0.28, 0.0, abs(r - 0.62));
		float cilia = pow(0.5 + 0.5 * sin(ang * 14.0), 3.0);
		float inner_ring = smoothstep(0.10, 0.0, abs(r - 0.38)) * 0.6;
		alpha = (ring * (0.35 + 0.65 * cilia) + inner_ring) * primary_color.a;
		col = mix(primary_color.rgb, vec3(0.85, 1.0, 1.0), cilia * 0.45);
	} else {
		// Segmented translucent rotifer torso (elongated along X)
		float taper = mix(0.68, 0.34, clamp((p.x + 1.0) * 0.5, 0.0, 1.0));
		float d = length(vec2(p.x * 0.92, p.y / max(taper, 0.15)));
		if (d > 1.02) {
			discard;
		}
		body_mask = smoothstep(1.0, 0.90, d);
		float rim = smoothstep(0.24, 0.0, 1.0 - d) * body_mask;
		float segs = pow(0.5 + 0.5 * sin(p.x * 16.0), 4.0) * 0.35 * body_mask;
		float organ = smoothstep(0.42, 0.05, length(vec2(p.x + 0.15, p.y * 1.4)));
		col = mix(core_color.rgb, primary_color.rgb, clamp(rim + segs, 0.0, 1.0));
		col = mix(col, vec3(0.45, 1.0, 0.65), organ * 0.65);
		alpha = mix(core_color.a, primary_color.a, rim + organ * 0.4) * body_mask;
	}

	float stream_wave = 0.5 + 0.5 * sin(dot(p, pull_dir) * 15.0 - TIME * 12.0 + seed * 6.28318);
	float siphon_glow = siphon_tip * (0.45 + 0.55 * stream_wave) * body_mask;
	col = mix(col, vec3(0.45, 1.0, 0.92), siphon_glow * 0.7);
	col = mix(col, vec3(0.25, 1.0, 0.62), edible_mix * 0.45);
	col = mix(col, vec3(1.0, 0.95, 0.9), hit_flash * 0.75);
	ALBEDO = col * (1.15 + siphon_glow * 1.0 + hit_flash * 0.8);
	ALPHA = clamp(alpha * layer_alpha, 0.0, 1.0);
}
