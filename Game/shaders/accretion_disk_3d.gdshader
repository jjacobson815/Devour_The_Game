shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled, fog_disabled;

uniform vec3 disk_primary_color : source_color = vec3(0.10, 0.92, 0.76);
uniform vec3 disk_secondary_color : source_color = vec3(0.45, 0.98, 0.92);
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.0833;
uniform float spin_speed = 0.22;
uniform float spin_phase = 0.0;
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
	float inner_r = max(horizon_radius, 0.04);
	float tuck_r = inner_r * 0.68;

	// Smooth monotonic gravity well plunging continuously into the event horizon with no shelf
	float t_in = clamp((r - tuck_r) / max(1.0 - tuck_r, 0.05), 0.0, 1.0);
	float fall_k = 0.14;
	float raw_well = (fall_k / (t_in + fall_k)) - (fall_k / (1.0 + fall_k));
	float max_well = 1.0 - (fall_k / (1.0 + fall_k));
	float well = clamp(raw_well / max_well, 0.0, 1.0) * smoothstep(1.0, 0.32, r);

	// Gentle 6-10s radial breathing modulation (~8.0s period with ~9.7s harmonic)
	float breath = 1.0 + 0.07 * sin(TIME * 0.7854 - r * 2.2 + 0.35 * sin(TIME * 0.648));
	float flare_amp = (1.0 + surge_strength * 0.45 + jet_strength * 0.35 + clamp(boss_strain, 0.0, 1.0) * 0.25) * breath;
	float skill_wave = sin(r * 12.0 - spin_phase * 2.0 - TIME * 0.45) * 0.028 * (surge_strength + jet_strength) * smoothstep(1.0, inner_r * 1.1, r);

	// Raised 3D spiral wave crests matching primary + slow counter-rotating arms
	float theta = atan(uv.y, uv.x);
	float log_r = log(max(r, 0.04));
	float is_boss = step(0.5, boss_mode);
	float eff_arms = mix(arms, 7.0, is_boss);
	float spiral_arg = theta * eff_arms + log_r * mix(8.2, 5.2, is_boss) - spin_phase * mix(1.0, 1.45, is_boss);
	float crest_wave = sin(spiral_arg);
	float seg_ridge = mix(1.0, 0.65 + 0.35 * sin(r * 40.0 - theta * 4.0 - spin_phase * 2.2), is_boss);
	float counter_crest = sin(theta * (eff_arms + 1.0) - log_r * 10.7 + TIME * 0.095) * 0.35;
	float crest_mask = smoothstep(inner_r * 0.85, inner_r * 1.65, r) * smoothstep(0.98, 0.24, r);
	float crest_disp = (crest_wave * seg_ridge + counter_crest * (1.0 - 0.5 * is_boss)) * funnel_depth * wave_crest_amp * (1.0 + 0.45 * surge_strength + 0.30 * jet_strength + 0.65 * is_boss) * crest_mask;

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

	if (r < min_r * 0.68 && boss_mode < 0.5 || r > 1.0) {
		ALBEDO = vec3(0.0);
		ALPHA = 0.0;
	} else if (boss_mode > 0.5) {
		float theta = atan(uv.y, uv.x);
		float log_r = log(max(r, 0.025));
		float n1 = fbm2(vec2(cos(theta), sin(theta)) * (1.8 + r * 3.5) + vec2(TIME * 0.08, -TIME * 0.06));
		float swirl_ang = theta + log_r * 3.45 - spin_phase * 1.35 + (n1 - 0.5) * 0.65;
		float arm_wave = sin(swirl_ang * 7.0);
		float arm_body = smoothstep(-0.12, 0.72, arm_wave);
		float arm_crest = pow(max(0.0, arm_wave), 2.6);
		float crevice = smoothstep(-0.28, 0.38, arm_wave);
		float seg_wave = 0.34 + 0.66 * pow(0.5 + 0.5 * sin(r * 54.0 - theta * 5.0 - spin_phase * 2.2), 1.8);
		float outer_taper = smoothstep(0.95, 0.44, r + 0.16 * arm_wave);
		float vortex_mask = arm_body * outer_taper * smoothstep(0.02, 0.16, r);

		vec3 deep_valley = vec3(0.005, 0.004, 0.026);
		vec3 emerald_teal = vec3(0.02, 0.42, 0.46);
		vec3 cyan_ridge = vec3(0.08, 0.80, 0.78);
		vec3 violet_vein = vec3(0.50, 0.10, 0.92);
		vec3 magenta_flare = vec3(0.90, 0.22, 0.82);
		float vein_mix = smoothstep(0.32, 0.88, sin(swirl_ang * 7.0 + 1.85) * 0.5 + 0.5);
		vec3 arm_col = mix(deep_valley, emerald_teal, crevice * 0.85);
		arm_col = mix(arm_col, cyan_ridge, arm_crest * seg_wave * 0.92);
		arm_col = mix(arm_col, violet_vein, vein_mix * 0.74 * (1.0 - r * 0.30));
		arm_col += magenta_flare * (pow(max(0.0, sin(r * 54.0 - theta * 5.0 - spin_phase * 2.2)), 6.0) * arm_crest * 0.58 + clamp(boss_strain, 0.0, 1.0) * 0.14);

		vec3 N = normalize(NORMAL);
		if (!FRONT_FACING) N = -N;
		vec3 V = normalize(VIEW);
		vec3 L_key = normalize(vec3(-0.52, 0.76, 0.38));
		vec3 H_key = normalize(L_key + V);
		float spec = pow(max(dot(N, H_key), 0.0), 56.0);
		float lit = 0.28 + 0.62 * clamp(dot(N, L_key), 0.0, 1.0);

		float eye_core = exp(-r * r * 205.0);
		vec3 eye_col = mix(vec3(0.10, 0.72, 0.88), vec3(0.92, 1.02, 1.12), eye_core);
		vec3 emitted = arm_col * vortex_mask * lit * 0.78 + vec3(0.50, 0.94, 0.98) * spec * vortex_mask * 0.35 + eye_col * eye_core * 1.05;
		ALBEDO = emitted;
		ALPHA = clamp(max(vortex_mask * 0.96, eye_core * 0.98), 0.0, 0.98);
	} else {
		float theta = atan(uv.y, uv.x);
		float r_norm = clamp((r - min_r) / max(1.0 - min_r, 0.001), 0.0, 1.0);
		float eff_arms = mix(arms, arms + 1.0, step(0.5, boss_mode));

		float log_r = log(max(r, 0.001));
		float shear = spin_phase / pow(max(r, 0.14), 0.72);

		// Seamless periodic turbulence drifting slowly across incommensurate time scales
		float ang_a = theta + log_r * 2.2 - spin_phase * 0.35;
		float ang_b = theta - log_r * 3.1 + TIME * 0.085;
		vec2 turb_uv_a = vec2(cos(ang_a), sin(ang_a)) * (1.2 + r * 3.8) + vec2(TIME * 0.043, -TIME * 0.031);
		vec2 turb_uv_b = vec2(cos(ang_b), sin(ang_b)) * (1.7 + r * 5.4) + vec2(-TIME * 0.029, TIME * 0.053);
		float turb_a = fbm2(turb_uv_a);
		float turb_b = fbm2(turb_uv_b + (turb_a - 0.5) * 0.85);
		float warp = (turb_a - 0.5) * 2.1 + (turb_b - 0.5) * 1.35;

		// Gentle 6-10s radial breathing (~8.0s period modulated by ~9.7s harmonic)
		float breath_phase = TIME * 0.7854 + 0.35 * sin(TIME * 0.648);
		float radial_breath = 0.5 + 0.5 * sin(breath_phase - r * 2.4);

		// Layered forward spiral arms, slow counter-rotating arms, and inner shear
		float spiral_phase = theta * eff_arms + log_r * 8.2 - spin_phase + warp;
		float spiral_wave = 0.5 + 0.5 * sin(spiral_phase);
		float counter_phase = theta * (eff_arms + 1.0) - log_r * 10.7 + TIME * 0.095 + warp * 0.85;
		float counter_wave = 0.5 + 0.5 * sin(counter_phase);
		float sub_spiral = 0.5 + 0.5 * sin(theta * (eff_arms * 2.0) + log_r * 13.0 - shear * 0.35 - TIME * 0.073 + turb_b * 2.6);
		float raw_arm = clamp(spiral_wave * 0.52 + counter_wave * 0.28 + sub_spiral * 0.20, 0.0, 1.0);
		float filaments = pow(smoothstep(0.14, 0.96, raw_arm), 2.55);
		float plasma_density = mix(turb_a * 0.18, filaments * (0.42 + 1.18 * turb_a), 0.93) * (0.90 + 0.22 * radial_breath);

		// Inner edge tucks smoothly under sphere equator; outer corona breathes gently
		float inner_cut = smoothstep(min_r * 0.68, min_r * 1.15, r);
		float outer_reach = 0.96 + 0.04 * radial_breath;
		float outer_fade = smoothstep(outer_reach, 0.24, r) * exp(-r_norm * (1.35 - 0.14 * radial_breath));
		float radial = inner_cut * outer_fade;

		// Relativistic Doppler swirl
		float doppler = clamp(1.0 + 0.48 * cos(theta - 0.35), 0.52, 1.62);

		// Photon-ring rim glow hugging the sunken 3D sphere equator
		float photon_r = min_r * 1.16;
		float photon_ring = exp(-pow((r - photon_r) * 72.0, 2.0)) * (1.10 + 0.18 * sin(breath_phase) + surge_strength * 0.45 + jet_strength * 0.35);

		// Vertical cavitation turbulence glow for Tiers 1-2 (seamless & slow-drifting)
		float cavitation_mask = 1.0 - smoothstep(2.0, 2.6, tier_index);
		float cav_ang = theta + log_r * 3.0 - spin_phase * 0.45;
		float cav_noise = value_noise(vec2(cos(cav_ang), sin(cav_ang)) * (2.5 + v_funnel_well * 4.5) + vec2(TIME * 0.14, -TIME * 0.22));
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

		// Occlude funnel behind and inside the sunken 3D event horizon sphere
		float sphere_mask = 1.0;
		if (shadow_radius_world > 0.001 && boss_mode < 0.5) {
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
