shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform int u_layer_mode = 0; // 0 = Schwarzschild core + HDR white-gold inner spiral; 1 = outer cyan/violet halo + sparks
uniform float u_tilt : hint_range(0.0, 0.5) = 0.14;
uniform float u_intensity : hint_range(0.0, 4.0) = 1.35;
uniform float u_spin_speed = 1.45;
uniform float u_horizon_radius : hint_range(0.04, 0.25) = 0.125;

float hash21(vec2 p) {
	p = fract(p * vec2(234.34, 435.345));
	p += dot(p, p + 34.23);
	return fract(p.x * p.y);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash21(i), hash21(i + vec2(1.0, 0.0)), u.x),
		mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), u.x),
		u.y
	);
}

float fbm2(vec2 p) {
	float v = 0.0;
	float amp = 0.55;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int k = 0; k < 3; k++) {
		v += amp * value_noise(p);
		p = rot * p * 2.12;
		amp *= 0.48;
	}
	return v;
}

void vertex() {
	float sx = length(MODEL_MATRIX[0].xyz);
	float sz = length(MODEL_MATRIX[2].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(normalize(INV_VIEW_MATRIX[0].xyz) * sx, 0.0),
		vec4(normalize(INV_VIEW_MATRIX[2].xyz), 0.0),
		vec4(-normalize(INV_VIEW_MATRIX[1].xyz) * sz, 0.0),
		MODEL_MATRIX[3]
	);
}

void fragment() {
	vec2 delta = UV - vec2(0.5);
	float r_round = length(delta);

	vec2 delta_spiral = vec2(delta.x, delta.y / max(1.0 - u_tilt, 0.5));
	float r_spiral = length(delta_spiral);
	float theta = atan(delta_spiral.y, delta_spiral.x);
	float log_r = log(max(r_spiral, 0.015));

	vec2 warp_q = vec2(
		fbm2(delta_spiral * 7.5 + vec2(TIME * 0.25, -TIME * 0.18)),
		fbm2(delta_spiral * 7.5 + vec2(-TIME * 0.21, TIME * 0.27) + vec2(5.2, 1.3))
	);
	float turb = fbm2(delta_spiral * 11.0 + warp_q * 2.2 - vec2(TIME * 0.42, TIME * 0.31));

	if (u_layer_mode == 0) {
		if (r_round >= 0.495) {
			ALBEDO = vec3(0.0);
			ALPHA = 0.0;
		} else {
			// Clamp inner r < 0.24 plasma emission/alpha so the black event horizon core never washes out
			float core_blackout = smoothstep(0.22, 0.26, r_round);
			float horizon_mask = 1.0 - smoothstep(0.195, 0.225, r_round);
			float inner_rim = exp(-pow((r_round - 0.255) * 46.0, 2.0)) * core_blackout;

			// Sweeping logarithmic spiral arms coiling violently into the event horizon
			float spiral_phase = theta + log_r * 3.4 - TIME * u_spin_speed + (turb - 0.5) * 1.65;
			float arms_main = pow(0.5 + 0.5 * sin(spiral_phase * 3.0), 1.75);
			float arms_fine = pow(0.5 + 0.5 * sin(spiral_phase * 7.0 + turb * 3.5), 2.8);

			float radial_env = smoothstep(0.495, 0.28, r_round) * smoothstep(0.22, 0.28, r_round) * core_blackout;
			float plasma_density = radial_env * (0.28 + 0.72 * arms_main) * (0.62 + 0.72 * turb) + arms_fine * radial_env * 0.58;

			vec3 hot_white_gold = vec3(2.15, 1.88, 1.25);
			vec3 amber_gold = vec3(1.85, 1.05, 0.28);
			vec3 outer_warm = vec3(0.88, 0.36, 0.12);

			float heat = clamp(exp(-(r_round - 0.24) * 6.5) * 0.88 + arms_main * 0.35 + inner_rim * 0.65, 0.0, 1.0);
			vec3 plasma_col = mix(outer_warm, amber_gold, smoothstep(0.05, 0.45, heat));
			plasma_col = mix(plasma_col, hot_white_gold, smoothstep(0.42, 0.95, heat));
			plasma_col += hot_white_gold * (inner_rim * 0.85);

			vec3 final_col = mix(plasma_col * u_intensity * core_blackout, vec3(0.0), horizon_mask);
			float plasma_alpha = clamp((plasma_density * 1.15 + inner_rim * 0.88) * smoothstep(0.495, 0.30, r_round) * core_blackout, 0.0, 1.0);
			ALBEDO = final_col;
			ALPHA = max(horizon_mask, plasma_alpha);
		}
	} else {
		if (r_round >= 0.495) {
			ALBEDO = vec3(0.0);
			ALPHA = 0.0;
		} else {
			// Ensure outer halo stays strictly zeroed inside r < 0.24 so black hole core remains pitch black
			float core_cut = smoothstep(0.22, 0.27, r_round);
			float spiral_outer = theta + log_r * 3.0 - TIME * (u_spin_speed * 0.72) + (turb - 0.5) * 2.0;
			float fil_a = pow(0.5 + 0.5 * sin(spiral_outer * 4.0), 2.1);
			float fil_b = pow(0.5 + 0.5 * cos(spiral_outer * 7.0 - turb * 2.8), 3.0);

			float outer_env = smoothstep(0.495, 0.24, r_round) * core_cut;
			float filament = outer_env * (fil_a * 0.75 + fil_b * 0.55) * (0.45 + 0.85 * turb);
			float indigo_mist = outer_env * smoothstep(0.48, 0.24, r_round) * 0.42;

			vec2 spark_uv = vec2(theta * 6.5 + log_r * 3.2 - TIME * 0.95, r_round * 28.0);
			vec2 spark_cell = floor(spark_uv);
			vec2 spark_f = fract(spark_uv) - 0.5;
			float spark_rnd = hash21(spark_cell);
			float spark_dist = length(spark_f - (vec2(hash21(spark_cell + 1.7), hash21(spark_cell + 4.3)) - 0.5) * 0.55);
			float twinkle = 0.55 + 0.45 * sin(TIME * (4.0 + spark_rnd * 6.0) + spark_rnd * 40.0);
			float spark = step(0.82, spark_rnd) * exp(-spark_dist * spark_dist * 44.0) * twinkle * smoothstep(0.495, 0.34, r_round) * core_cut;

			vec3 cyan_col = vec3(0.28, 0.88, 1.38);
			vec3 violet_col = vec3(0.42, 0.22, 1.15);
			vec3 spark_col = mix(vec3(1.5, 1.3, 0.88), vec3(0.75, 1.35, 1.6), fract(spark_rnd * 17.3));

			vec3 halo_col = mix(violet_col, cyan_col, clamp(fil_a * 0.65 + (1.0 - r_round * 2.0) * 0.35, 0.0, 1.0));
			vec3 final_col = (halo_col * filament + vec3(0.18, 0.16, 0.55) * indigo_mist + spark_col * spark * 2.4) * u_intensity * core_cut;
			float alpha = clamp((filament * 0.78 + indigo_mist * 0.65 + spark * 0.92) * smoothstep(0.495, 0.35, r_round) * core_cut, 0.0, 0.92);
			ALBEDO = final_col;
			ALPHA = alpha;
		}
	}
}
