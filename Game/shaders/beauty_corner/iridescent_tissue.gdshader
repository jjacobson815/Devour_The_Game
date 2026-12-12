shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform float u_irid_strength : hint_range(0.0, 2.0) = 1.0;
uniform float u_sss_strength : hint_range(0.0, 2.5) = 1.0;
uniform float u_ao_power : hint_range(0.5, 3.0) = 1.65;
uniform float u_base_darkness : hint_range(0.2, 2.0) = 1.0;
uniform float u_pore_scale : hint_range(0.5, 10.0) = 3.2;
uniform vec3 u_vortex_pos = vec3(3.8, 0.3, -1.2);
uniform float u_time = 0.0;
uniform bool u_is_background = false;
// F-09 quality switch. false = original finite-difference pore normals (4 pore-field evaluations per pixel; the
// signed-off look, whose dense dark-pit sparkle comes from the 0.035 step aliasing the fine octave).
// true = exact analytic gradient from the same Voronoi pass (1 evaluation, about 2.3x cheaper; smoother, glossier dimples).
uniform bool u_fast_pore_normals = false;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec4 v_vert_color;

vec3 hash33(vec3 p) {
	p = vec3(
		dot(p, vec3(127.1, 311.7, 74.7)),
		dot(p, vec3(269.5, 183.3, 246.1)),
		dot(p, vec3(113.5, 271.9, 124.6))
	);
	return fract(sin(p) * 43758.5453123);
}

// Returns vec4(nearest_dist, edge_dist, cell_hash, 0.0); nearest_r = (nearest feature point - x).
vec4 voronoi3d(vec3 x, out vec3 nearest_r) {
	vec3 n = floor(x);
	vec3 f = fract(x);
	float md1 = 8.0;
	float md2 = 8.0;
	vec3 best_g = vec3(0.0);
	nearest_r = vec3(1.0, 0.0, 0.0);
	for (int k = -1; k <= 1; k++) {
		for (int j = -1; j <= 1; j++) {
			for (int i = -1; i <= 1; i++) {
				vec3 g = vec3(float(i), float(j), float(k));
				vec3 o = hash33(n + g);
				vec3 r = g + (0.15 + 0.70 * o) - f;
				float d = dot(r, r);
				if (d < md1) {
					md2 = md1;
					md1 = d;
					best_g = n + g;
					nearest_r = r;
				} else if (d < md2) {
					md2 = d;
				}
			}
		}
	}
	float d1 = sqrt(md1);
	float d2 = sqrt(md2);
	float cell_id = fract(sin(dot(best_g, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
	return vec4(d1, d2 - d1, cell_id, 0.0);
}

float smoothstep_slope(float e0, float e1, float x) {
	float t = clamp((x - e0) / (e1 - e0), 0.0, 1.0);
	return 6.0 * t * (1.0 - t) / (e1 - e0);
}

// Pore field plus its world-space gradient in one pass (F-09). The gradient is analytic: the distance to the
// nearest Voronoi feature changes along -r/|r| (times the domain scale), multiplied by the smoothstep slope.
// This replaces three extra finite-difference evaluations (6 of 8 Voronoi lookups per pixel). The warp term's
// own derivative is ignored (amplitude 0.14), so the pore pattern is unchanged.
float eval_pore_field(vec3 wp, float scale, out float out_cell, out vec3 grad) {
	// Organic domain warp so micro-pores read as cellular tissue pits rather than uniform dots
	vec3 warp = sin(wp.yzx * 2.7 + wp.zxy * 1.3) * 0.14;
	vec3 r0;
	vec3 r1;
	float scale1 = scale * 2.45;
	vec4 v0 = voronoi3d((wp + warp) * scale, r0);
	vec4 v1 = voronoi3d((wp - warp * 0.6) * scale1 + vec3(11.3, 4.7, 19.1), r1);
	float pit0 = smoothstep(0.14, 0.56, v0.x);
	float pit1 = smoothstep(0.12, 0.50, v1.x);
	out_cell = mix(v0.z, v1.z, 0.35);
	vec3 dd0 = -r0 / max(v0.x, 1e-4) * scale;
	vec3 dd1 = -r1 / max(v1.x, 1e-4) * scale1;
	float sum = pit0 * 0.70 + pit1 * 0.30;
	grad = (sum > 0.0 && sum < 1.0)
		? (smoothstep_slope(0.14, 0.56, v0.x) * 0.70) * dd0 + (smoothstep_slope(0.12, 0.50, v1.x) * 0.30) * dd1
		: vec3(0.0);
	return clamp(sum, 0.0, 1.0);
}

// Deep teal -> electric cyan -> violet -> hot magenta -> gold
vec3 thin_film_palette(float phase) {
	float t = fract(phase);
	vec3 c0 = vec3(0.02, 0.36, 0.44);
	vec3 c1 = vec3(0.05, 0.92, 1.00);
	vec3 c2 = vec3(0.46, 0.16, 0.98);
	vec3 c3 = vec3(1.00, 0.14, 0.64);
	vec3 c4 = vec3(1.00, 0.78, 0.20);
	float s = t * 5.0;
	if (s < 1.0) return mix(c0, c1, s);
	if (s < 2.0) return mix(c1, c2, s - 1.0);
	if (s < 3.0) return mix(c2, c3, s - 2.0);
	if (s < 4.0) return mix(c3, c4, s - 3.0);
	return mix(c4, c0, s - 4.0);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_vert_color = COLOR;
}

void fragment() {
	float vert_ao = clamp(v_vert_color.r, 0.05, 1.0);
	float ridge = clamp(v_vert_color.g, 0.0, 1.0);
	float thinness = clamp(v_vert_color.b, 0.0, 1.0);
	float zone = clamp(v_vert_color.a, 0.0, 1.0);

	float scale = u_is_background ? u_pore_scale * 0.65 : u_pore_scale;
	float micro_cell = 0.0;
	vec3 pore_grad_world;
	float pore_center = eval_pore_field(v_world_pos, scale, micro_cell, pore_grad_world);
	if (!u_fast_pore_normals) {
		float eps = 0.035;
		float dummy_c = 0.0;
		vec3 dummy_g;
		float px = eval_pore_field(v_world_pos + vec3(eps, 0.0, 0.0), scale, dummy_c, dummy_g);
		float py = eval_pore_field(v_world_pos + vec3(0.0, eps, 0.0), scale, dummy_c, dummy_g);
		float pz = eval_pore_field(v_world_pos + vec3(0.0, 0.0, eps), scale, dummy_c, dummy_g);
		pore_grad_world = vec3(px - pore_center, py - pore_center, pz - pore_center) / eps;
	}

	vec3 n_world = normalize(v_world_normal - pore_grad_world * (u_is_background ? 0.14 : 0.30));
	NORMAL = normalize((VIEW_MATRIX * vec4(n_world, 0.0)).xyz);

	float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float fresnel = pow(1.0 - ndotv, 2.05);

	float micro_ao = mix(0.28, 1.0, pore_center);
	float combined_ao = clamp(vert_ao * micro_ao, 0.05, 1.0);
	float ao_shaded = pow(combined_ao, u_ao_power);

	vec3 flat_dark = mix(vec3(0.035, 0.045, 0.095), vec3(0.08, 0.11, 0.22), ridge * 0.55 + fresnel * 0.35);
	flat_dark /= max(u_base_darkness, 0.2);

	if (u_is_background) {
		float depth_fade = clamp((-v_world_pos.z - 4.0) / 18.0, 0.0, 1.0);
		vec3 bg_base = mix(vec3(0.025, 0.075, 0.135), vec3(0.012, 0.042, 0.085), depth_fade);
		vec3 bg_rim = vec3(0.05, 0.26, 0.38) * fresnel * u_irid_strength;
		ALBEDO = (bg_base + bg_rim) * ao_shaded;
		ROUGHNESS = mix(0.76, 0.52, ridge * 0.4 + fresnel * 0.3);
		SPECULAR = 0.28;
		METALLIC = 0.04;
		AO = combined_ao;
		BACKLIGHT = vec3(0.02, 0.08, 0.14) * fresnel;
		EMISSION = vec3(0.0);
	} else {
		float phase = fresnel * 2.25
			+ ridge * 1.15
			+ micro_cell * 0.55
			+ dot(v_world_pos, vec3(0.11, 0.17, 0.09))
			+ sin(u_time * 0.35) * 0.03;
		vec3 irid_col = thin_film_palette(phase);

		float irid_mask = clamp((fresnel * 0.85 + ridge * 0.72) * (0.35 + 0.65 * pore_center), 0.0, 1.0);
		vec3 lit_tissue = mix(flat_dark, irid_col * (0.65 + 0.55 * ridge), clamp(irid_mask * u_irid_strength, 0.0, 1.0));

		vec3 to_vortex = u_vortex_pos - v_world_pos;
		float dist_vortex = length(to_vortex);
		vec3 dir_vortex = dist_vortex > 0.001 ? to_vortex / dist_vortex : vec3(1.0, 0.0, 0.0);
		float prox = exp(-dist_vortex * 0.22);
		float facing = clamp(dot(n_world, dir_vortex) * 0.5 + 0.5, 0.0, 1.0);
		float right_arch_weight = smoothstep(0.55, 0.98, zone);
		float sss_mask = clamp((thinness * 0.65 + right_arch_weight * 0.75) * (0.40 + 0.60 * prox) * (0.45 + 0.55 * facing), 0.0, 1.0) * u_sss_strength;

		vec3 warm_amber = vec3(1.0, 0.46, 0.14);
		vec3 fleshy_pink = vec3(0.95, 0.34, 0.44);
		vec3 sss_col = mix(fleshy_pink, warm_amber, clamp(right_arch_weight * 0.65 + prox * 0.45, 0.0, 1.0));

		ALBEDO = mix(lit_tissue, lit_tissue * 0.65 + sss_col * 0.32, sss_mask * 0.45) * ao_shaded;

		float ridge_wet = clamp(ridge * 0.78 + fresnel * 0.45 * pore_center, 0.0, 1.0);
		ROUGHNESS = mix(0.46, 0.08, ridge_wet);
		SPECULAR = 0.88;
		METALLIC = mix(0.12, 0.36, fresnel);
		AO = combined_ao;
		BACKLIGHT = sss_col * sss_mask * 1.35;
		EMISSION = sss_col * sss_mask * (0.14 + 0.12 * thinness) * (0.4 + 0.6 * combined_ao);
	}
}
