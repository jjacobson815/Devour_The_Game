shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec4 u_color_primary : source_color = vec4(0.10, 0.86, 0.84, 1.0);
uniform vec4 u_color_secondary : source_color = vec4(0.98, 0.54, 0.14, 1.0);
uniform vec4 u_color_rim : source_color = vec4(0.45, 0.98, 1.00, 1.0);
uniform float u_emission_strength : hint_range(0.0, 8.0) = 1.35;
uniform float u_rim_power : hint_range(0.5, 8.0) = 2.6;
uniform float u_rim_intensity : hint_range(0.0, 6.0) = 1.85;
uniform float u_cell_scale : hint_range(1.0, 40.0) = 11.0;
uniform float u_pulse_speed : hint_range(0.0, 10.0) = 2.2;
uniform float u_hit_flash : hint_range(0.0, 1.0) = 0.0;
uniform bool u_translucent = false;

varying vec3 v_local_pos;
varying vec3 v_local_nrm;

vec3 hash33(vec3 p) {
	p = vec3(
		dot(p, vec3(127.1, 311.7, 74.7)),
		dot(p, vec3(269.5, 183.3, 246.1)),
		dot(p, vec3(113.5, 271.9, 124.6))
	);
	return fract(sin(p) * 43758.5453123);
}

// Returns vec2(closestDist, cellHash) for chitin micro-cells & bioluminescent pores
vec2 cell_noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	float min_d = 8.0;
	float cell_id = 0.0;
	for (int z = -1; z <= 1; z++) {
		for (int y = -1; y <= 1; y++) {
			for (int x = -1; x <= 1; x++) {
				vec3 g = vec3(float(x), float(y), float(z));
				vec3 o = hash33(i + g);
				vec3 r = g + (0.15 + 0.70 * o) - f;
				float d = dot(r, r);
				if (d < min_d) {
					min_d = d;
					cell_id = o.x;
				}
			}
		}
	}
	return vec2(sqrt(min_d), cell_id);
}

void vertex() {
	v_local_pos = VERTEX;
	v_local_nrm = NORMAL;
}

void fragment() {
	vec3 base_nrm = normalize(NORMAL);
	vec3 view_dir = normalize(VIEW);

	// Dorsal-to-ventral & anterior-posterior bioluminescent gradient
	float dorsal_mask = clamp(v_local_nrm.y * 0.55 + 0.52 + v_local_pos.y * 0.35, 0.0, 1.0);
	float tail_grad = clamp(v_local_pos.z * 0.5 + 0.5, 0.0, 1.0);
	float grad = clamp(mix(dorsal_mask, 1.0 - tail_grad, 0.25), 0.0, 1.0);

	// Chitin micro-cell bump & shimmer
	vec2 cells = cell_noise(v_local_pos * u_cell_scale);
	float bump_field = smoothstep(0.08, 0.65, cells.x);
	vec3 dpdx = dFdx(VERTEX);
	vec3 dpdy = dFdy(VERTEX);
	float dbdx = dFdx(bump_field);
	float dbdy = dFdy(bump_field);
	vec3 surf_grad = dpdx * dbdx + dpdy * dbdy;
	float grad_len = length(surf_grad);
	vec3 perturbed_nrm = base_nrm;
	if (grad_len > 1e-5 && grad_len < 50.0) {
		perturbed_nrm = normalize(base_nrm - clamp(surf_grad * 1.4, vec3(-0.32), vec3(0.32)));
	}
	NORMAL = perturbed_nrm;

	float ndotv = clamp(dot(perturbed_nrm, view_dir), 0.0, 1.0);
	float fresnel = pow(1.0 - ndotv, u_rim_power);

	// Glowing bioluminescent dorsal pores & veins
	float spot_mask = smoothstep(0.32, 0.06, cells.x) * step(0.46, cells.y) * smoothstep(0.32, 0.78, dorsal_mask);
	float pulse = 0.78 + 0.22 * sin(TIME * u_pulse_speed + cells.y * 6.2831 + v_local_pos.z * 3.5);
	float shimmer = 0.85 + 0.15 * sin(TIME * (u_pulse_speed * 1.7) + ndotv * 6.0 + v_local_pos.x * 5.0);

	vec3 body_col = mix(u_color_secondary.rgb, u_color_primary.rgb, grad);
	body_col = mix(body_col * 0.78, body_col * 1.18, bump_field);

	// Wet chitin surface response
	ROUGHNESS = mix(0.14, 0.24, 1.0 - bump_field);
	SPECULAR = 0.90;
	METALLIC = 0.08;
	CLEARCOAT = 0.75;
	CLEARCOAT_ROUGHNESS = 0.10;

	vec3 core_glow = mix(u_color_secondary.rgb, u_color_primary.rgb, 0.55) * (0.32 * pulse);
	vec3 spot_glow = mix(u_color_rim.rgb, u_color_secondary.rgb, 0.30) * (spot_mask * 2.1 * pulse);
	vec3 rim_glow = u_color_rim.rgb * (fresnel * u_rim_intensity * shimmer);

	vec3 emission_col = (core_glow + spot_glow + rim_glow) * u_emission_strength;
	if (u_translucent) {
		// Inner organelle/flagella mode: strong bioluminescent subsurface core glow
		emission_col = (body_col * (0.95 * pulse) + rim_glow * 1.25) * u_emission_strength;
	}

	// Impact hit flash: warm white-gold burst that preserves silhouette & carapace details
	vec3 flash_col = vec3(1.0, 0.88, 0.54);
	float flash_k = clamp(u_hit_flash, 0.0, 1.0);
	ALBEDO = mix(body_col, flash_col, flash_k * 0.48);
	EMISSION = emission_col + flash_col * (flash_k * 2.35);
}
