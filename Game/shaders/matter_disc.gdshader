shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

// Tier 1: Organic bioluminescent micro-life (bacilli w/ flagella, coccoid/spiral bacteria,
// bacteriophages w/ landing-gear legs, viral capsids, vesicles/nucleoli, mitochondria w/ cristae,
// and dissolving cytoplasmic bio-shards). Tiers 2-5 retain celestial asteroids/crystals/gas giants.
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform vec2 primary_attractor_pos = vec2(0.0);
uniform vec3 primary_light_color : source_color = vec3(0.20, 0.96, 0.82);
uniform float tier_index = 1.0;

varying vec4 v_custom; // (visual_type, norm_mass, spark_strain, random_seed)
varying vec2 v_light_uv_dir;
varying float v_aspect;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.53);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash21(i), hash21(i + vec2(1.0, 0.0)), u.x),
		mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), u.x),
		u.y
	);
}

float sd_segment(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a;
	vec2 ba = b - a;
	float h = clamp(dot(pa, ba) / max(dot(ba, ba), 1e-5), 0.0, 1.0);
	return length(pa - ba * h);
}

float sd_capsule(vec2 p, vec2 a, vec2 b, float r) {
	return sd_segment(p, a, b) - r;
}

float sd_hexagon(vec2 p, float r) {
	const vec3 k = vec3(-0.866025404, 0.5, 0.577350269);
	p = abs(p);
	p -= 2.0 * min(dot(k.xy, p), 0.0) * k.xy;
	p -= vec2(clamp(p.x, -k.z * r, k.z * r), r);
	return length(p) * sign(p.y);
}

float rock_height(vec2 p, float seed) {
	float n = vnoise(p * 3.4 + vec2(seed * 17.3, seed * 9.1)) * 0.65
	        + vnoise(p * 7.2 - vec2(seed * 5.7, seed * 13.4)) * 0.35;
	float crater = exp(-dot(p - vec2(0.22 * cos(seed * 9.0), 0.22 * sin(seed * 9.0)), p - vec2(0.22 * cos(seed * 9.0), 0.22 * sin(seed * 9.0))) * 14.0);
	return n - crater * 0.35;
}

void vertex() {
	v_custom = INSTANCE_CUSTOM;
	float sx = length(MODEL_MATRIX[0].xyz);
	float sz = length(MODEL_MATRIX[2].xyz);
	v_aspect = clamp(sx / max(sz, 1e-4), 0.4, 4.0);

	vec2 stretch_dir = sx > 1e-4 ? normalize(vec2(MODEL_MATRIX[0].x, MODEL_MATRIX[0].z)) : vec2(1.0, 0.0);
	vec3 view_pos = (VIEW_MATRIX * MODEL_MATRIX[3]).xyz;
	vec2 vr = (VIEW_MATRIX * vec4(stretch_dir.x, 0.0, stretch_dir.y, 0.0)).xy;
	float vlen = length(vr);
	vec2 rx = vlen > 1e-4 ? vr / vlen : vec2(1.0, 0.0);
	vec2 rz = vec2(rx.y, -rx.x);

	vec2 to_sing_world = primary_attractor_pos - MODEL_MATRIX[3].xz;
	vec2 to_sing_view = (VIEW_MATRIX * vec4(to_sing_world.x, 0.0, to_sing_world.y, 0.0)).xy;
	vec2 local_light = vec2(dot(to_sing_view, rx), dot(to_sing_view, rz));
	float ll = length(local_light);
	v_light_uv_dir = ll > 1e-4 ? local_light / ll : vec2(0.7071, -0.7071);

	MODELVIEW_MATRIX = mat4(
		vec4(rx.x * sx, rx.y * sx, 0.0, 0.0),
		vec4(0.0, 0.0, 1.0, 0.0),
		vec4(rz.x * sz, rz.y * sz, 0.0, 0.0),
		vec4(view_pos, 1.0)
	);
}

void render_bio_microorganism(vec2 uv, float vis_type, float spark, float seed, vec3 base_rgb, out vec3 out_col, out float out_alpha) {
	vec3 col = vec3(0.0);
	float a = 0.0;
	vec2 p = vec2(uv.x * v_aspect, uv.y);

	// 1. Dissolving bio-shards & glowing cytoplasmic droplets on disintegration / high velocity strain
	if (spark > 0.35 || (vis_type >= 0.80 && vis_type < 0.90)) {
		float streak = exp(-uv.y * uv.y * 8.5) * smoothstep(1.0, 0.05, abs(uv.x));
		float d_head = length((uv - vec2(0.25, 0.0)) * vec2(1.1, 1.6));
		float drop1 = exp(-d_head * d_head * 6.5);
		float d_trail_a = length((uv - vec2(-0.22, 0.16 * sin(seed * 12.0))) * 2.4);
		float d_trail_b = length((uv - vec2(-0.55, -0.14 * cos(seed * 9.0))) * 3.1);
		float droplets = exp(-d_trail_a * d_trail_a * 8.0) * 0.85 + exp(-d_trail_b * d_trail_b * 10.0) * 0.70;
		float shard = smoothstep(0.45, 0.12, length(uv * vec2(0.9, 1.8))) * step(0.35, vnoise(uv * 5.0 + seed * 11.0));
		vec3 bio_glow = mix(base_rgb * 1.35, vec3(0.55, 1.25, 1.12), clamp(drop1 + droplets * 0.5, 0.0, 1.0));
		col = mix(bio_glow, primary_light_color * 1.4, 0.42);
		a = clamp(streak * 0.55 + drop1 * 0.92 + droplets * 0.75 + shard * 0.45, 0.0, 0.96);
		out_col = col;
		out_alpha = a;
		return;
	}

	// 2. Rod-shaped Bacilli bacteria with waving flagella & electron-microscope micro-rim glow
	if (vis_type < 0.20) {
		float t_swim = TIME * (3.2 + seed * 2.0) + seed * 31.4;
		float spine_wobble = 0.05 * sin(p.x * 2.8 - t_swim);
		vec2 bp = vec2(p.x - 0.18 * v_aspect, p.y - spine_wobble);
		float half_len = 0.36 * v_aspect;
		float cap_r = 0.44;
		float sd = sd_capsule(bp, vec2(-half_len, 0.0), vec2(half_len, 0.0), cap_r);
		float body_mask = smoothstep(0.05, -0.04, sd);

		// Fine surface pili cilia along capsule outer margin
		float theta = atan(bp.y, bp.x);
		float pili = smoothstep(0.14, 0.0, sd) * (1.0 - body_mask) * pow(max(0.0, sin(theta * 26.0 + t_swim * 0.4)), 4.0) * 0.55;

		// Trailing hair-like flagella (3 sinusoidal filaments extending behind the left pole)
		float tail_start = 0.18 * v_aspect - half_len - cap_r * 0.55;
		float tail_end = -0.96 * v_aspect;
		float flag_alpha = 0.0;
		if (p.x < tail_start + 0.08 && p.x > tail_end) {
			float tail_t = clamp((tail_start - p.x) / max(tail_start - tail_end, 0.1), 0.0, 1.0);
			float tail_fade = smoothstep(1.0, 0.12, tail_t) * smoothstep(0.0, 0.08, tail_t);
			for (int f = 0; f < 3; f++) {
				float fi = float(f) - 1.0;
				float wave = sin(tail_t * (9.5 + float(f) * 2.1) - TIME * (8.5 + float(f) * 1.4) + seed * 19.0 + fi * 1.7);
				float fy = fi * 0.12 * (0.35 + tail_t) + wave * (0.14 + 0.18 * tail_t);
				float df = abs(p.y - fy);
				flag_alpha += exp(-df * df * 1650.0) * tail_fade * (f == 1 ? 0.95 : 0.68);
			}
		}

		// Electron-microscope micro-rim illumination + stippled ribosome interior
		float rim_norm = clamp(1.0 + sd / cap_r, 0.0, 1.0);
		float micro_rim = pow(clamp(rim_norm, 0.0, 1.0), 0.35) * (1.0 - smoothstep(0.05, 0.32, rim_norm));
		float double_wall = exp(-pow((sd + 0.045) * 38.0, 2.0));
		float granules = smoothstep(0.56, 0.85, vnoise(bp * 11.5 + vec2(seed * 23.0, t_swim * 0.05)));
		float light_bias = 0.68 + 0.32 * max(0.0, dot(normalize(bp + 1e-4), v_light_uv_dir));

		vec3 interior_col = base_rgb * (0.28 + 0.42 * granules) * light_bias;
		vec3 rim_col = mix(base_rgb * 1.35, vec3(0.76, 1.0, 0.96), 0.55);
		col = interior_col * body_mask + rim_col * (micro_rim * 0.85 + double_wall * 0.95 + pili) + rim_col * (flag_alpha * 0.88);
		a = clamp(max(body_mask * 0.88, max(pili, flag_alpha * 0.85)), 0.0, 0.95);
	}
	// 3. Spiral Spirochete / Coccoid Bacteria
	else if (vis_type < 0.30) {
		if (seed < 0.50) {
			// Wiggling spiral bacterium (spirochete)
			float sx_span = 0.72 * v_aspect;
			float wave_y = 0.24 * sin(p.x * 6.2 + TIME * 4.5 + seed * 20.0);
			float d_spiral = abs(p.y - wave_y);
			float end_cap = smoothstep(sx_span, sx_span * 0.68, abs(p.x));
			float core_w = 0.14 * (0.65 + 0.35 * sin(p.x * 12.0));
			float body = smoothstep(core_w + 0.04, core_w - 0.03, d_spiral) * end_cap;
			float rim = exp(-pow((d_spiral - core_w * 0.8) * 32.0, 2.0)) * end_cap;
			col = base_rgb * (0.40 * body + 1.25 * rim) + primary_light_color * (rim * 0.45);
			a = clamp(max(body * 0.85, rim * 0.9), 0.0, 0.95);
		} else {
			// Coccoid / Diplococci spheres with electron micro-rim glow
			vec2 c1 = vec2(-0.22, 0.04 * sin(TIME * 2.0 + seed * 10.0));
			vec2 c2 = vec2(0.22, -0.04 * sin(TIME * 2.0 + seed * 10.0));
			float r_coc = 0.42 + 0.03 * sin(TIME * 3.0 + seed * 15.0);
			float d_coc = min(length(p - c1), length(p - c2)) - r_coc;
			float mask = smoothstep(0.04, -0.04, d_coc);
			float rim = exp(-pow((d_coc + 0.03) * 32.0, 2.0));
			float inner_dots = smoothstep(0.65, 0.88, vnoise(p * 8.0 + seed * 17.0));
			col = base_rgb * (0.26 + 0.45 * inner_dots) * mask + mix(base_rgb, vec3(0.80, 1.0, 0.98), 0.5) * rim * 1.25;
			a = clamp(max(mask * 0.82, rim * 0.9), 0.0, 0.95);
		}
	}
	// 4. Bacteriophages (icosahedral head + collar + sheath + 6 landing-gear legs) & Viral Capsids
	else if (vis_type < 0.45) {
		if (seed < 0.66) {
			// T4 Bacteriophage oriented along +p.x (head on right +0.34, legs trailing toward -0.60)
			float rot = (seed - 0.33) * 1.4;
			float cr = cos(rot);
			float sr = sin(rot);
			vec2 q = mat2(vec2(cr, -sr), vec2(sr, cr)) * p;
			float wobble = 0.03 * sin(TIME * 4.0 + seed * 25.0);

			// Hexagonal icosahedral head
			float head_d = sd_hexagon((q - vec2(0.38, 0.0)) * vec2(0.95, 1.05), 0.28);
			float head_mask = smoothstep(0.03, -0.02, head_d);
			float head_rim = exp(-pow(head_d * 38.0, 2.0));
			float facet_line = exp(-abs(q.y) * 28.0) * head_mask * 0.45 + exp(-abs(head_d + 0.14) * 32.0) * head_mask * 0.45;

			// Helical tail sheath
			float sheath_d = sd_capsule(q, vec2(-0.18, 0.0), vec2(0.12, 0.0), 0.065);
			float sheath_stripes = 0.65 + 0.35 * sin(q.x * 75.0);
			float sheath = smoothstep(0.025, -0.015, sheath_d) * sheath_stripes;

			// Baseplate & 6 jointed landing-gear legs
			float legs = 0.0;
			for (int k = 0; k < 3; k++) {
				float side = k == 0 ? 0.0 : (k == 1 ? 1.0 : -1.0);
				float spread = 0.38 + float(k) * 0.16;
				vec2 base_pt = vec2(-0.18, side * 0.06);
				vec2 knee_pt = vec2(-0.32 + wobble * side, side * spread * 0.72);
				vec2 foot_pt = vec2(-0.56 - float(k) * 0.04, side * (spread * 0.92 + wobble));
				legs = max(legs, smoothstep(0.028, 0.008, sd_segment(q, base_pt, knee_pt)));
				legs = max(legs, smoothstep(0.024, 0.006, sd_segment(q, knee_pt, foot_pt)));
				// Extra mid legs
				vec2 knee_b = vec2(-0.24, side * spread * 0.98);
				vec2 foot_b = vec2(-0.46, side * (spread * 1.18 - wobble));
				legs = max(legs, smoothstep(0.022, 0.006, sd_segment(q, base_pt, knee_b)) * 0.85);
				legs = max(legs, smoothstep(0.020, 0.005, sd_segment(q, knee_b, foot_b)) * 0.85);
			}

			vec3 rim_c = mix(base_rgb * 1.35, vec3(0.75, 0.98, 1.0), 0.55);
			col = base_rgb * (head_mask * 0.38 + sheath * 0.85) + rim_c * (head_rim * 1.2 + facet_line + legs * 0.95);
			a = clamp(max(head_mask * 0.88, max(head_rim * 0.92, max(sheath * 0.9, legs * 0.9))), 0.0, 0.96);
		} else {
			// Spiky polyhedral viral capsid
			float theta = atan(p.y, p.x) + TIME * 0.35 + seed * 6.28;
			float rad = length(p);
			float capsid_d = sd_hexagon(p, 0.42);
			float spikes = 0.0;
			float spike_angle = abs(sin(theta * 5.0));
			if (rad > 0.34 && rad < 0.78) {
				spikes = pow(1.0 - spike_angle, 10.0) * smoothstep(0.78, 0.34, rad);
				float knob = exp(-pow((rad - 0.74) * 18.0, 2.0)) * pow(1.0 - spike_angle, 6.0);
				spikes += knob * 1.3;
			}
			float core = smoothstep(0.03, -0.03, capsid_d);
			float core_rim = exp(-pow(capsid_d * 34.0, 2.0));
			vec3 viral_col = mix(base_rgb, vec3(0.68, 0.96, 1.0), 0.45);
			col = viral_col * (core * 0.42 + core_rim * 1.25 + spikes * 1.15);
			a = clamp(max(core * 0.86, max(core_rim, spikes * 0.9)), 0.0, 0.95);
		}
	}
	// 5. Lysosomes, Vesicle Bubbles & Nucleoli Fragments
	else if (vis_type < 0.63) {
		float rad = length(p);
		float r_outer = 0.74 + 0.04 * sin(TIME * 2.2 + seed * 14.0);
		float vesicle = smoothstep(r_outer + 0.04, r_outer - 0.03, rad);
		float outer_rim = exp(-pow((rad - r_outer * 0.95) * 18.0, 2.0));
		float inner_rim = exp(-pow((rad - r_outer * 0.78) * 14.0, 2.0)) * 0.55;
		// Glossy refractive lens highlight + glowing inner nucleoli droplets
		float spec = exp(-dot(p - vec2(0.26, -0.26), p - vec2(0.26, -0.26)) * 22.0) * 0.85;
		float nuc1 = exp(-dot(p - vec2(-0.18 * cos(seed * 9.0), 0.18 * sin(seed * 9.0)), p - vec2(-0.18 * cos(seed * 9.0), 0.18 * sin(seed * 9.0))) * 26.0);
		float nuc2 = exp(-dot(p - vec2(0.20 * sin(seed * 14.0), 0.22 * cos(seed * 14.0)), p - vec2(0.20 * sin(seed * 14.0), 0.22 * cos(seed * 14.0))) * 34.0);
		vec3 fluid = base_rgb * (0.18 + 0.22 * (1.0 - rad / r_outer));
		vec3 membrane = mix(base_rgb * 1.3, vec3(0.75, 1.0, 0.95), 0.55);
		col = fluid * vesicle + membrane * (outer_rim * 1.18 + inner_rim) + vec3(0.85, 1.0, 0.98) * (spec + nuc1 * 0.9 + nuc2 * 0.75);
		a = clamp(max(vesicle * 0.76, max(outer_rim * 0.95, spec * 0.8)), 0.0, 0.94);
	}
	// 6. Mitochondria Organelles (Double Membrane + Folded Inner Cristae)
	else if (vis_type < 0.80) {
		float bend = 0.12 * (p.x * p.x - 0.35);
		vec2 mp = vec2(p.x, p.y - bend);
		float half_len = 0.44 * v_aspect;
		float r_mito = 0.44;
		float sd_outer = sd_capsule(mp, vec2(-half_len, 0.0), vec2(half_len, 0.0), r_mito);
		float sd_inner = sd_capsule(mp, vec2(-half_len * 0.92, 0.0), vec2(half_len * 0.92, 0.0), r_mito * 0.76);

		float outer_mask = smoothstep(0.04, -0.03, sd_outer);
		float inner_mask = smoothstep(0.03, -0.02, sd_inner);
		float outer_wall = exp(-pow(sd_outer * 28.0, 2.0));
		float inner_wall = exp(-pow(sd_inner * 30.0, 2.0));

		// Folded serpentine cristae membrane ridges across the mitochondrial matrix
		float cristae_wave = sin(mp.x * 13.5 + seed * 9.0) * (r_mito * 0.58);
		float crista_ribbon = exp(-pow((abs(mp.y - cristae_wave * 0.65) - 0.035) * 18.0, 2.0))
		                    + exp(-pow(abs(sin(mp.x * 13.5 + seed * 9.0)) * 6.5, 2.0)) * smoothstep(r_mito * 0.74, r_mito * 0.20, abs(mp.y));
		float cristae = clamp(crista_ribbon, 0.0, 1.0) * inner_mask;

		vec3 matrix_col = base_rgb * 0.25;
		vec3 crista_col = mix(base_rgb * 1.45, vec3(0.62, 1.0, 0.88), 0.45);
		col = matrix_col * outer_mask + crista_col * (outer_wall * 1.05 + inner_wall * 0.75 + cristae * 1.10);
		a = clamp(max(outer_mask * 0.85, outer_wall * 0.95), 0.0, 0.95);
	}
	// 7. Mitotic Boss fallback / large multi-lobed Lipid Node
	else {
		float pulse = 0.85 + 0.12 * sin(TIME * 2.0 + atan(p.y, p.x) * 6.0);
		float r = length(p) / pulse;
		float mask = smoothstep(0.95, 0.78, r);
		float rim = exp(-pow((r - 0.84) * 16.0, 2.0));
		col = base_rgb * (mask * 0.35 + rim * 1.25);
		a = clamp(max(mask * 0.78, rim * 0.92), 0.0, 0.95);
	}

	if (spark > 0.05 && spark <= 0.35) {
		float k = (spark - 0.05) / 0.30;
		col = mix(col, primary_light_color * 1.55 + vec3(0.25, 0.55, 0.48), k * 0.55);
	}

	out_col = col;
	out_alpha = a;
}

void fragment() {
	vec2 uv = (UV - vec2(0.5)) * 2.0;
	float d = length(uv);
	float vis_type = v_custom.x;
	float norm_mass = v_custom.y;
	float spark = clamp(v_custom.z, 0.0, 1.0);
	float seed = v_custom.w;

	float bio_mix = 1.0 - smoothstep(1.25, 2.0, tier_index);
	vec3 col = vec3(0.0);
	float a = 0.0;

	if (bio_mix >= 0.5) {
		render_bio_microorganism(uv, vis_type, spark, seed, COLOR.rgb, col, a);
	} else if (spark > 0.35) {
		float streak = exp(-uv.y * uv.y * 7.5) * smoothstep(1.0, 0.05, abs(uv.x));
		float hot_core = exp(-dot(uv * vec2(1.1, 2.8), uv * vec2(1.1, 2.8)) * 2.5);
		vec3 spark_col = mix(primary_light_color * 1.5, vec3(2.3, 1.65, 0.75), hot_core);
		col = mix(COLOR.rgb, spark_col, clamp(spark, 0.4, 1.0));
		a = clamp(streak * (0.65 + 0.55 * hot_core), 0.0, 1.0);
	} else if (vis_type >= 0.45) {
		vec2 sphere_uv = uv / 0.92;
		float r2 = dot(sphere_uv, sphere_uv);
		a = smoothstep(1.0, 0.91, sqrt(r2));
		if (a > 0.001) {
			vec3 N = vec3(sphere_uv, sqrt(max(0.0, 1.0 - r2)));
			float tilt = (seed - 0.5) * 0.9;
			float ct = cos(tilt);
			float st = sin(tilt);
			vec2 rot_uv = mat2(vec2(ct, -st), vec2(st, ct)) * sphere_uv;

			float turb = vnoise(rot_uv * 4.2 + vec2(TIME * 0.06, seed * 11.0));
			float band_freq = (vis_type >= 0.80 ? 12.0 : 7.5) + fract(seed * 13.7) * 5.0;
			float bands = 0.5 + 0.5 * sin(rot_uv.y * band_freq + turb * 2.8 + seed * 18.0);
			float fine_bands = 0.5 + 0.5 * cos(rot_uv.y * band_freq * 2.1 - turb * 1.6);

			vec3 dark_band = COLOR.rgb * vec3(0.45, 0.36, 0.32);
			vec3 light_band = mix(COLOR.rgb, vec3(0.95, 0.88, 0.76), 0.55);
			vec3 surf = mix(dark_band, light_band, bands * 0.75 + fine_bands * 0.25);

			if (vis_type >= 0.80) {
				vec2 eye_delta = (rot_uv - vec2(0.22 * sin(seed * 6.28), -0.18)) * vec2(1.0, 1.85);
				float eye = exp(-dot(eye_delta, eye_delta) * 18.0);
				surf = mix(surf, vec3(0.95, 0.42, 0.24), eye * 0.75);
			}

			float ndl = max(0.0, dot(N.xy, v_light_uv_dir));
			float fresnel_rim = pow(1.0 - N.z, 1.65) * max(0.0, dot(normalize(sphere_uv + 1e-4), v_light_uv_dir));
			float shadow_side = 0.08 + 0.88 * pow(ndl, 0.85);
			col = surf * shadow_side + primary_light_color * (fresnel_rim * 1.75 + pow(ndl, 2.2) * 0.35);
		}
	} else {
		float rot_ang = seed * 6.28318 + TIME * (0.15 + seed * 0.22);
		float ca = cos(rot_ang);
		float sa = sin(rot_ang);
		vec2 ruv = mat2(vec2(ca, -sa), vec2(sa, ca)) * uv;
		float phi = atan(ruv.y, ruv.x);

		float facets = vis_type >= 0.25
			? 0.72 + 0.14 * cos(phi * 3.0 + seed * 11.0) + 0.08 * cos(phi * 5.0 - seed * 7.0)
			: 0.72 + 0.14 * cos(phi * 3.0 + seed * 13.0) + 0.08 * sin(phi * 5.0 + seed * 7.0) + 0.04 * cos(phi * 7.0);
		a = smoothstep(facets + 0.04, facets - 0.03, d);

		if (a > 0.001) {
			float eps = 0.035;
			float h0 = rock_height(ruv, seed);
			float hx = rock_height(ruv + vec2(eps, 0.0), seed);
			float hy = rock_height(ruv + vec2(0.0, eps), seed);
			vec2 grad_rot = vec2(hx - h0, hy - h0) / eps;
			vec2 grad = mat2(vec2(ca, sa), vec2(-sa, ca)) * grad_rot;

			vec2 n_xy = clamp(uv / max(facets, 0.25), vec2(-0.95), vec2(0.95));
			vec3 N = normalize(vec3(n_xy * 0.78 + grad * 0.36, sqrt(max(0.08, 1.0 - dot(n_xy, n_xy) * 0.65))));

			float ndl = max(0.0, dot(N.xy, v_light_uv_dir));
			float rim = pow(max(0.0, dot(normalize(uv + 1e-4), v_light_uv_dir)), 1.35) * smoothstep(0.28, facets, d);
			float rock_shade = 0.14 + 0.78 * ndl * (0.65 + 0.55 * h0);

			vec3 albedo = COLOR.rgb * (0.72 + 0.48 * h0);
			col = albedo * rock_shade + primary_light_color * (rim * 1.55 + pow(ndl, 2.0) * 0.35);

			if (vis_type >= 0.25) {
				float vein = smoothstep(0.62, 0.88, vnoise(ruv * 5.5 + vec2(seed * 19.0)));
				float shard_core = exp(-d * d * 2.8);
				col += COLOR.rgb * (vein * 1.25 + shard_core * 0.55);
			}
		}

		if (spark > 0.05 && spark <= 0.35) {
			float k = (spark - 0.05) / 0.30;
			col = mix(col, primary_light_color * 1.85 + vec3(0.45, 0.25, 0.05), k * 0.65);
		}
	}

	ALBEDO = col;
	ALPHA = a * layer_alpha;
}
