shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// Tier 1 (normal): Whirling iridescent biological siphon / gravity vortex.
// Tier 1 (boss_mode > 0.5): Dividing "Mitotic Leviathan" dual-nucleus super-cell w/ spindle fibers, chromatids & pseudopodia.
// Tiers 2-5: Relativistic turbulent logarithmic spiral accretion disk with HDR photon ring.
uniform vec3 disk_primary_color : source_color = vec3(0.10, 0.92, 0.76);
uniform vec3 disk_secondary_color : source_color = vec3(0.45, 0.98, 0.92);
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.17;
uniform float spin_speed = 0.22;
uniform float spin_phase = 0.0;
uniform float arms = 3.0;
uniform float intensity = 2.0;
uniform float pull_ring_strength : hint_range(0.0, 1.0) = 0.25;
uniform float tier_index = 1.0;
uniform float shadow_radius_world = 0.0;
uniform float shadow_height_offset = 0.0;
uniform float funnel_depth = 0.35;
uniform float surge_strength : hint_range(0.0, 2.0) = 0.0;
uniform float boss_mode = 0.0;
uniform float boss_strain = 0.0;

varying vec3 v_center_view;
varying vec3 v_axis_x_view;
varying vec3 v_axis_z_view;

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

float sd_seg(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a;
	vec2 ba = b - a;
	float h = clamp(dot(pa, ba) / max(dot(ba, ba), 1e-5), 0.0, 1.0);
	return length(pa - ba * h);
}

void render_mitotic_leviathan(vec2 uv, out vec3 out_col, out float out_alpha) {
	// Abyssal Bio-Sovereign: massive multi-armed segmented logarithmic spiral vortex
	float r = length(uv);
	if (r > 0.98) {
		out_col = vec3(0.0);
		out_alpha = 0.0;
		return;
	}

	float theta = atan(uv.y, uv.x);
	float log_r = log(max(r, 0.025));

	// Organic tentacle curl + 7 primary segmented spiral arms
	float n1 = fbm2(vec2(cos(theta), sin(theta)) * (1.8 + r * 3.5) + vec2(TIME * 0.08, -TIME * 0.06));
	float n2 = fbm2(uv * 6.0 - vec2(TIME * 0.11, TIME * 0.09));
	float swirl_ang = theta + log_r * 3.45 - spin_phase * 1.35 + (n1 - 0.5) * 0.65;

	// Segmented organic/chitinous ridges along each tentacle — rich high-contrast teal/violet/magenta, no white washout
	float arm_wave = sin(swirl_ang * 7.0);
	float arm_body = smoothstep(-0.18, 0.68, arm_wave);
	float arm_crest = pow(max(0.0, arm_wave), 2.8);
	float crevice = smoothstep(-0.35, 0.35, arm_wave);

	float seg_wave = 0.38 + 0.62 * pow(0.5 + 0.5 * sin(r * 54.0 - theta * 5.0 - spin_phase * 2.2 + n2 * 1.4), 1.6);
	float rib_highlight = pow(max(0.0, sin(r * 54.0 - theta * 5.0 - spin_phase * 2.2)), 6.0);

	float outer_taper = smoothstep(0.95, 0.44, r + 0.16 * arm_wave);
	float inner_swirl = smoothstep(0.02, 0.16, r);
	float vortex_mask = arm_body * outer_taper * inner_swirl;

	vec3 deep_valley = vec3(0.015, 0.012, 0.065);
	vec3 emerald_teal = vec3(0.03, 0.38, 0.44);
	vec3 cyan_ridge = vec3(0.12, 0.78, 0.84);
	vec3 violet_vein = vec3(0.42, 0.12, 0.82);
	vec3 magenta_flare = vec3(0.82, 0.24, 0.78);

	float vein_mix = smoothstep(0.32, 0.88, sin(swirl_ang * 7.0 + 1.85) * 0.5 + 0.5);
	vec3 arm_col = mix(deep_valley, emerald_teal, crevice * 0.82);
	arm_col = mix(arm_col, cyan_ridge, arm_crest * seg_wave * 0.85);
	arm_col = mix(arm_col, violet_vein, vein_mix * 0.68 * (1.0 - r * 0.35));
	arm_col += magenta_flare * (rib_highlight * arm_crest * 0.55 + clamp(boss_strain, 0.0, 1.0) * 0.18);

	// Crisp specular wet highlights on raised spiral segments
	vec2 radial_dir = uv / max(r, 1e-4);
	float key_lit = 0.40 + 0.72 * clamp(dot(radial_dir, normalize(vec2(-0.55, -0.65))), -0.35, 1.0);
	float spec = pow(max(0.0, arm_crest * seg_wave), 8.0) * 0.85;

	// Compact blazing white-cyan event horizon core
	float eye_core = exp(-r * r * 145.0);
	float eye_ring = exp(-pow((r - 0.11) * 30.0, 2.0)) * 0.55;
	vec3 eye_col = mix(vec3(0.18, 0.84, 0.96), vec3(0.95, 1.05, 1.15), eye_core);

	float outer_aura = exp(-r * r * 5.0) * (0.14 + 0.12 * n2);
	vec3 aura_col = mix(violet_vein, cyan_ridge, 0.35) * outer_aura;

	vec3 col = arm_col * vortex_mask * key_lit * 0.92
	         + vec3(0.65, 0.96, 1.0) * spec * vortex_mask
	         + eye_col * (eye_core * 1.10 + eye_ring)
	         + aura_col;

	float alpha = clamp(max(vortex_mask * 0.94, max(eye_core * 0.98, outer_aura * 0.65)), 0.0, 0.96);
	out_col = col;
	out_alpha = alpha;
}

float compute_disk_height(vec2 uv) {
	float r = length(uv);
	float inner_r = max(horizon_radius, 0.04);
	float tuck_r = inner_r * 0.72;

	float t_in = clamp((r - tuck_r) / max(1.0 - tuck_r, 0.05), 0.0, 1.0);
	float fall_k = 0.16;
	float raw_well = (fall_k / (t_in + fall_k)) - (fall_k / (1.0 + fall_k));
	float max_well = 1.0 - (fall_k / (1.0 + fall_k));
	float well = clamp(raw_well / max_well, 0.0, 1.0) * smoothstep(1.0, 0.32, r);

	float breath = 1.0 + 0.06 * sin(TIME * 0.7854 - r * 2.0 + 0.35 * sin(TIME * 0.648));
	float theta = atan(uv.y, uv.x);
	float log_r = log(max(r, 0.04));
	float is_bio = 1.0 - smoothstep(1.25, 2.0, tier_index);
	float eff_arms = mix(arms, 4.0, is_bio);
	float crest_wave = sin(theta * eff_arms + log_r * 8.5 - spin_phase) + 0.32 * sin(theta * (eff_arms + 1.0) - log_r * 10.7 + TIME * 0.095);
	float crest_mask = smoothstep(inner_r * 0.85, inner_r * 1.65, r) * smoothstep(0.98, 0.24, r);
	float crest = crest_wave * funnel_depth * (0.14 + 0.06 * surge_strength) * crest_mask;

	return -well * funnel_depth * (0.65 + 0.35 * surge_strength) * breath + crest;
}

void vertex() {
	vec2 uv = (UV - vec2(0.5)) * 2.0;
	if (boss_mode < 0.5) {
		float h_c = compute_disk_height(uv);
		VERTEX.y += h_c;

		float eps = 0.015;
		float h_px = compute_disk_height(uv + vec2(eps, 0.0));
		float h_nx = compute_disk_height(uv - vec2(eps, 0.0));
		float h_pz = compute_disk_height(uv + vec2(0.0, eps));
		float h_nz = compute_disk_height(uv - vec2(0.0, eps));
		float dh_dx = (h_px - h_nx) / eps;
		float dh_dz = (h_pz - h_nz) / eps;
		NORMAL = normalize(vec3(-dh_dx, 1.0, -dh_dz));
	}

	v_axis_x_view = normalize((VIEW_MATRIX * vec4(MODEL_MATRIX[0].xyz, 0.0)).xyz);
	v_axis_z_view = normalize((VIEW_MATRIX * vec4(MODEL_MATRIX[2].xyz, 0.0)).xyz);
	vec3 sphere_world = MODEL_MATRIX[3].xyz + vec3(0.0, shadow_height_offset, 0.0);
	v_center_view = (VIEW_MATRIX * vec4(sphere_world, 1.0)).xyz;
}

void fragment() {
	vec2 uv = (UV - vec2(0.5)) * 2.0;

	if (boss_mode > 0.5) {
		vec3 boss_col;
		float boss_alpha;
		render_mitotic_leviathan(uv, boss_col, boss_alpha);
		ALBEDO = boss_col;
		ALPHA = boss_alpha;
	} else {
		float r = length(uv);
		float min_r = max(horizon_radius, 0.04);

		if (r < min_r * 0.72 || r > 1.0) {
			ALBEDO = vec3(0.0);
			ALPHA = 0.0;
		} else {
			float theta = atan(uv.y, uv.x);
			float r_norm = clamp((r - min_r) / max(1.0 - min_r, 0.001), 0.0, 1.0);
			float is_bio = 1.0 - smoothstep(1.25, 2.0, tier_index);
			float eff_arms = mix(arms, 4.0, is_bio);

			// Seamless domain-warped 2-octave FBM turbulence with slow non-repeating drift
			float shear = spin_phase / pow(max(r, 0.12), 0.72);
			float log_r = log(max(r, 0.001));
			float ang_a = theta + log_r * 2.3 - spin_phase * 0.35;
			float ang_b = theta - log_r * 3.2 + TIME * 0.085;
			vec2 turb_uv_a = vec2(cos(ang_a), sin(ang_a)) * (1.2 + r * 3.8) + vec2(TIME * 0.043, -TIME * 0.031);
			vec2 turb_uv_b = vec2(cos(ang_b), sin(ang_b)) * (1.7 + r * 5.6) + vec2(-TIME * 0.029, TIME * 0.053);
			float turb_a = fbm2(turb_uv_a);
			float turb_b = fbm2(turb_uv_b + (turb_a - 0.5) * 0.85);
			float warp = (turb_a - 0.5) * 2.1 + (turb_b - 0.5) * 1.25;

			// Gentle 6-10s radial breathing (~8.0s period modulated by ~9.7s harmonic)
			float breath_phase = TIME * 0.7854 + 0.35 * sin(TIME * 0.648);
			float radial_breath = 0.5 + 0.5 * sin(breath_phase - r * 2.4);

			// Layered primary spiral arms, slow counter-rotating arms, and inner shear
			float spiral_phase = theta * eff_arms + log_r * 8.5 - spin_phase + warp;
			float spiral_wave = 0.5 + 0.5 * sin(spiral_phase);
			float counter_phase = theta * (eff_arms + 1.0) - log_r * 10.9 + TIME * 0.095 + warp * 0.85;
			float counter_wave = 0.5 + 0.5 * sin(counter_phase);
			float sub_spiral = 0.5 + 0.5 * sin(theta * (eff_arms * 2.0) + log_r * 13.0 - shear * 0.35 - TIME * 0.073 + turb_b * 2.6);
			float raw_arm = clamp(spiral_wave * 0.52 + counter_wave * 0.28 + sub_spiral * 0.20, 0.0, 1.0);
			float filaments = pow(smoothstep(0.14, 0.96, raw_arm), 2.55);
			float plasma_density = mix(turb_a * 0.18, filaments * (0.42 + 1.18 * turb_a), 0.93) * (0.90 + 0.22 * radial_breath);

			// Inner edge tucks cleanly into sphere equator + breathing outer corona decay
			float inner_cut = smoothstep(min_r * 0.72, min_r * 1.15, r);
			float outer_reach = 0.96 + 0.04 * radial_breath;
			float outer_fade = smoothstep(outer_reach, 0.26, r) * exp(-r_norm * (1.35 - 0.14 * radial_breath));
			float radial = inner_cut * outer_fade;

			// Relativistic Doppler / vortex current illumination
			float doppler_axis = cos(theta - 0.35);
			float doppler = clamp(1.0 + 0.48 * doppler_axis, 0.52, 1.62);

			vec3 grad_col = mix(disk_secondary_color, disk_primary_color, pow(r_norm, 0.42));
			if (is_bio > 0.01) {
				// Iridescent thin-film diffraction ribbons (teal/cyan/emerald + faint violet/amber oil-sheen highlights)
				vec3 irid = 0.55 + 0.45 * cos(spiral_phase * 0.65 + r_norm * 4.2 + vec3(0.2, 2.2, 4.1));
				float sheen_mask = smoothstep(0.55, 0.92, sub_spiral) * (1.0 - r_norm * 0.65);
				grad_col = mix(grad_col, mix(grad_col, irid, 0.48), sheen_mask * is_bio * 0.75);
				// Fine bioluminescent micro-speckles drifting calmly inside siphon vortex
				float speck_ang = theta + log_r * 2.0 - spin_phase * 0.45;
				float bio_specks = smoothstep(0.76, 0.96, value_noise(vec2(cos(speck_ang), sin(speck_ang)) * (3.0 + r * 12.0) + vec2(TIME * 0.08, -TIME * 0.11)));
				plasma_density += bio_specks * 0.28 * is_bio;
			}
			vec3 hot_core = mix(grad_col, disk_secondary_color * 1.25 + vec3(0.22), exp(-r_norm * 8.5) * 0.52);

			// Crisp inner photon/siphon ring hugging the sunken 3D sphere equator
			float photon_r = min_r * 1.16;
			float photon_ring = exp(-pow((r - photon_r) * 80.0, 2.0)) * (1.10 + 0.18 * sin(breath_phase));
			float soft_corona = exp(-pow((r - 0.50) * 3.8, 2.0)) * pull_ring_strength * 0.14 * (0.9 + 0.2 * radial_breath);

			// 3D directional shading & spiral-crest normal perturbation
			float r_safe = max(r, 0.08);
			float dphase = cos(spiral_phase);
			vec2 radial_dir = uv / r_safe;
			vec2 tang_dir = vec2(-uv.y, uv.x) / r_safe;
			vec2 wave_grad = dphase * (radial_dir * (8.5 / r_safe) + tang_dir * (eff_arms / r_safe)) * 0.026 * smoothstep(1.0, 0.18, r);
			vec3 N = normalize(NORMAL);
			if (!FRONT_FACING) {
				N = -N;
			}
			N = normalize(N - v_axis_x_view * wave_grad.x - v_axis_z_view * wave_grad.y);
			vec3 V = normalize(VIEW);
			vec3 L_key = normalize(vec3(-0.52, 0.76, 0.38));
			vec3 H_key = normalize(L_key + V);
			float crest_lit = 0.60 + 0.72 * clamp(dot(N, L_key), 0.0, 1.0);
			float crest_spec = pow(max(dot(N, H_key), 0.0), 40.0);

			float sphere_mask = 1.0;
			if (shadow_radius_world > 0.001) {
				vec3 rel_view = VERTEX - v_center_view;
				float dist3 = length(rel_view);
				float inside_mask = smoothstep(shadow_radius_world * 0.92, shadow_radius_world * 1.04, dist3);
				float behind_mask = 1.0;
				if (rel_view.z < 0.0) {
					float screen_d = length(rel_view.xy);
					behind_mask = smoothstep(shadow_radius_world * 0.94, shadow_radius_world * 1.06, screen_d);
				}
				sphere_mask = min(inside_mask, behind_mask);
			}

			float tier_boost = 1.0 + clamp((tier_index - 1.0) * 0.04, 0.0, 0.16);
			float eff_int = (intensity * tier_boost) / (1.0 + intensity * 0.25);
			vec3 spec_col = mix(disk_secondary_color, vec3(1.0), 0.72) * crest_spec * (0.42 + 0.85 * plasma_density) * radial;
			vec3 emitted = (hot_core * plasma_density * radial * doppler * crest_lit * 1.85
			              + spec_col
			              + mix(disk_secondary_color, vec3(1.25), 0.48) * photon_ring
			              + disk_primary_color * soft_corona) * eff_int * sphere_mask;
			float alpha = clamp((radial * plasma_density * 1.25 + crest_spec * 0.40 * radial + photon_ring * 0.88 + soft_corona) * sphere_mask, 0.0, 0.96);

			ALBEDO = emitted;
			ALPHA = alpha;
		}
	}
}
