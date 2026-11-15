shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, shadows_disabled, fog_disabled;

uniform vec3 disk_primary_color : source_color = vec3(0.10, 0.92, 0.76);
uniform vec3 disk_secondary_color : source_color = vec3(0.45, 0.98, 0.92);
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.0833;
uniform float spin_speed = 1.8;
uniform float arms = 3.0;
uniform float intensity = 2.0;
uniform float tier_index = 1.0;
uniform float surge_strength : hint_range(0.0, 2.0) = 0.0;
uniform float jet_strength : hint_range(0.0, 2.0) = 0.0;
uniform float funnel_depth = 1.4;
uniform float wave_crest_amp : hint_range(0.0, 0.5) = 0.16;
uniform float shadow_radius_world = 0.0;
uniform float shadow_height_offset = 0.0;
uniform float boss_mode = 0.0;
uniform float boss_strain = 0.0;

varying float v_funnel_well;
varying float v_crest;
varying vec3 v_center_view;

float hash21(vec2 p) {
	p = fract(p * vec2(234.34, 435.345));
	p += dot(p, p + 34.23);
	return fract(p.x * p.y);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm2(vec2 p) {
	float v = 0.0;
	float amp = 0.55;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int k = 0; k < 2; k++) {
		v += amp * value_noise(p);
		p = rot * p * 2.15;
		amp *= 0.45;
	}
	return v;
}

float compute_funnel_height(vec2 uv, out float out_well, out float out_crest) {
	float r = length(uv);

	// Smoothly clamped 1/r gravitational funnel plunging along -Y into the event horizon
	float safe_r = max(r, 0.14);
	float raw_well = 1.0 / safe_r - 1.0;
	float max_well = 1.0 / 0.14 - 1.0;
	float well = clamp(raw_well / max_well, 0.0, 1.0) * smoothstep(1.0, 0.18, r);

	float flare_amp = 1.0 + surge_strength * 0.45 + jet_strength * 0.35 + clamp(boss_strain, 0.0, 1.0) * 0.25;
	float skill_wave = sin(r * 14.0 - TIME * spin_speed * 2.4) * 0.035 * (surge_strength + jet_strength) * smoothstep(1.0, 0.15, r);

	// Raised 3D spiral wave crests matching the fragment spiral phase
	float theta = atan(uv.y, uv.x);
	float log_r = log(max(r, 0.06));
	float eff_arms = mix(arms, arms + 1.0, step(0.5, boss_mode));
	float crest_wave = sin(theta * eff_arms + log_r * 8.2 - TIME * spin_speed);
	float crest_mask = smoothstep(0.06, 0.22, r) * smoothstep(0.98, 0.24, r);
	float crest_disp = crest_wave * funnel_depth * wave_crest_amp * (1.0 + 0.45 * surge_strength + 0.30 * jet_strength) * crest_mask;

	out_well = well;
	out_crest = crest_wave * crest_mask;
	return -well * funnel_depth * flare_amp - skill_wave + crest_disp;
}

void vertex() {
	vec2 uv = (UV - vec2(0.5)) * 2.0;

	float well_c;
	float crest_c;
	float h_c = compute_funnel_height(uv, well_c, crest_c);
	VERTEX.y += h_c;

	// Finite-difference surface partials for 3D displaced normal-based specular/directional lighting
	float eps = 0.015;
	float w_tmp;
	float c_tmp;
	float h_px = compute_funnel_height(uv + vec2(eps, 0.0), w_tmp, c_tmp);
	float h_nx = compute_funnel_height(uv - vec2(eps, 0.0), w_tmp, c_tmp);
	float h_pz = compute_funnel_height(uv + vec2(0.0, eps), w_tmp, c_tmp);
	float h_nz = compute_funnel_height(uv - vec2(0.0, eps), w_tmp, c_tmp);

	// PlaneMesh local xz span is [-0.5, 0.5] while uv is [-1, 1], so d_local_xz = eps
	float dh_dx = (h_px - h_nx) / eps;
	float dh_dz = (h_pz - h_nz) / eps;
	NORMAL = normalize(vec3(-dh_dx, 1.0, -dh_dz));

	v_funnel_well = well_c;
	v_crest = crest_c;
	vec3 sphere_world = MODEL_MATRIX[3].xyz + vec3(0.0, shadow_height_offset, 0.0);
	v_center_view = (VIEW_MATRIX * vec4(sphere_world, 1.0)).xyz;
}

void fragment() {
	vec2 uv = (UV - vec2(0.5)) * 2.0;
	float r = length(uv);
	float min_r = max(horizon_radius, 0.04);

	if (r < min_r * 0.88 || r > 1.0) {
		ALBEDO = vec3(0.0);
		ALPHA = 0.0;
	} else {
		float theta = atan(uv.y, uv.x);
		float r_norm = clamp((r - min_r) / max(1.0 - min_r, 0.001), 0.0, 1.0);
		float eff_arms = mix(arms, arms + 1.0, step(0.5, boss_mode));

		float log_r = log(max(r, 0.001));
		float shear = TIME * spin_speed / pow(max(r, 0.14), 0.85);

		vec2 turb_uv_a = vec2(theta * 2.0 + log_r * 3.6 - TIME * spin_speed * 0.55, r * 7.5 - TIME * 0.25);
		vec2 turb_uv_b = vec2(theta * 3.0 - log_r * 5.0 - TIME * spin_speed * 0.85, r * 11.5 + TIME * 0.18);
		float turb_a = fbm2(turb_uv_a);
		float turb_b = fbm2(turb_uv_b);
		float warp = (turb_a - 0.5) * 2.2 + (turb_b - 0.5) * 1.3;

		// High-contrast logarithmic spiral arms
		float spiral_phase = theta * eff_arms + log_r * 8.2 - TIME * spin_speed + warp;
		float spiral_wave = 0.5 + 0.5 * sin(spiral_phase);
		float sub_spiral = 0.5 + 0.5 * sin(theta * (eff_arms * 2.0) + log_r * 12.5 - shear * 0.35 + turb_b * 3.0);
		float raw_arm = clamp(spiral_wave * 0.68 + sub_spiral * 0.32, 0.0, 1.0);
		float filaments = pow(smoothstep(0.14, 0.96, raw_arm), 2.75);
		float plasma_density = mix(turb_a * 0.16, filaments * (0.40 + 1.20 * turb_a), 0.94);

		// Inner event horizon ramp and outer corona decay
		float inner_cut = smoothstep(min_r * 0.88, min_r + 0.022, r);
		float outer_fade = smoothstep(1.0, 0.24, r) * exp(-r_norm * 1.35);
		float radial = inner_cut * outer_fade;

		// Relativistic Doppler swirl
		float doppler = clamp(1.0 + 0.48 * cos(theta - 0.35), 0.52, 1.62);

		// Photon-ring rim glow at horizon_radius
		float photon_r = min_r + 0.010;
		float photon_ring = exp(-pow((r - photon_r) * 76.0, 2.0)) * (1.15 + surge_strength * 0.45 + jet_strength * 0.35);

		// Vertical cavitation turbulence glow for Tiers 1-2
		float cavitation_mask = 1.0 - smoothstep(2.0, 2.6, tier_index);
		float cav_noise = value_noise(vec2(theta * 5.0 + log_r * 9.0 - TIME * 1.8, v_funnel_well * 10.0 - TIME * 2.2));
		float cavitation = smoothstep(0.55, 0.92, cav_noise) * v_funnel_well * cavitation_mask;

		vec3 grad_col = mix(disk_secondary_color, disk_primary_color, pow(r_norm, 0.45));
		if (boss_mode > 0.5) {
			vec3 strain_col = vec3(1.0, 0.38, 0.75);
			grad_col = mix(grad_col, strain_col, clamp(boss_strain * 0.65, 0.0, 0.75));
		}

		// 3D normal-based directional & specular lighting on displaced spiral wave crests
		vec3 N = normalize(NORMAL);
		if (!FRONT_FACING) {
			N = -N;
		}
		vec3 V = normalize(VIEW);
		vec3 L_key = normalize(vec3(-0.52, 0.76, 0.38));
		vec3 H_key = normalize(L_key + V);
		float ndotl = clamp(dot(N, L_key), 0.0, 1.0);
		float crest_lit = 0.56 + 0.76 * ndotl;
		float crest_spec = pow(max(dot(N, H_key), 0.0), 40.0);
		float wall_fresnel = pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 2.8);

		// Occlude funnel behind the elevated 3D event horizon sphere
		float sphere_mask = 1.0;
		if (shadow_radius_world > 0.001 && boss_mode < 0.5) {
			vec3 rel_view = VERTEX - v_center_view;
			if (rel_view.z < 0.0) {
				float screen_d = length(rel_view.xy);
				sphere_mask = smoothstep(shadow_radius_world * 0.94, shadow_radius_world * 1.06, screen_d);
			}
		}

		float skill_boost = 1.0 + surge_strength * 0.55 + jet_strength * 0.45;
		float tier_boost = 1.0 + clamp((tier_index - 1.0) * 0.04, 0.0, 0.16);
		float eff_int = (intensity * tier_boost * skill_boost) / (1.0 + intensity * 0.25);

		vec3 ring_col = mix(disk_secondary_color, vec3(1.25), 0.48);
		vec3 cav_col = mix(disk_primary_color, vec3(0.65, 1.0, 0.95), 0.5);
		vec3 spec_col = mix(disk_secondary_color, vec3(1.0), 0.72) * crest_spec * (0.50 + 0.90 * plasma_density) * radial;
		vec3 wall_col = disk_primary_color * wall_fresnel * v_funnel_well * 0.40;
		float crest_boost = 1.0 + 0.22 * max(v_crest, 0.0);

		vec3 emitted = (grad_col * plasma_density * radial * doppler * crest_lit * crest_boost * 1.80
		              + spec_col
		              + wall_col
		              + ring_col * photon_ring
		              + cav_col * cavitation * 0.90) * eff_int * sphere_mask;
		float alpha = clamp((radial * plasma_density * 1.24 + crest_spec * 0.45 * radial + photon_ring * 0.86 + cavitation * 0.48) * sphere_mask, 0.0, 0.96);

		ALBEDO = emitted;
		ALPHA = alpha;
	}
}
