shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx, fog_disabled;

uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float tier_index = 1.0;
uniform vec3 primary_light_color : source_color = vec3(0.20, 0.96, 0.82);
uniform float wobble_amp = 0.06;
uniform float sss_strength = 0.55;

varying vec4 v_custom;    // x: phase/seed [0,1], y: archetype (0..5+), z: strain/velocity, w: instance alpha [0,1]
varying vec3 v_local_pos; // un-deformed local sphere space [-0.5, 0.5]
varying vec3 v_world_normal;

void vertex() {
	v_custom = INSTANCE_CUSTOM;
	v_local_pos = VERTEX;

	float seed = INSTANCE_CUSTOM.x;
	float phase = seed * 6.2831853 + TIME * 2.4;
	float archetype = INSTANCE_CUSTOM.y;
	float strain = clamp(INSTANCE_CUSTOM.z, 0.0, 2.5);

	float vn_len = length(NORMAL);
	vec3 vn = vn_len > 1e-5 ? (NORMAL / vn_len) : vec3(0.0, 1.0, 0.0);
	vec3 wn = MODEL_NORMAL_MATRIX * vn;
	float wn_len = length(wn);
	v_world_normal = wn_len > 1e-5 ? (wn / wn_len) : vec3(0.0, 1.0, 0.0);

	// Radial strain elongation along local +X (swim / velocity heading in MultiMeshBridge)
	if (strain > 0.001) {
		float stretch = 1.0 + strain * 0.42;
		float squash = 1.0 / sqrt(max(1.0 + strain * 0.35, 0.001));
		VERTEX.x *= stretch;
		VERTEX.yz *= squash;
	}

	// Flagellar undulation along trailing -X pole for Tier 1 Flagellated Protozoa (2) and Bacteria (3)
	if (tier_index < 1.5 && archetype >= 1.5 && archetype <= 3.5) {
		float tail_weight = 1.0 - smoothstep(-0.48, 0.22, v_local_pos.x);
		float swim_wave = sin(v_local_pos.x * 8.5 + TIME * 9.0 + seed * 18.0);
		VERTEX.z += swim_wave * (0.14 + strain * 0.08) * tail_weight;
		VERTEX.y += cos(v_local_pos.x * 6.5 + TIME * 7.5 + seed * 12.0) * 0.05 * tail_weight;
	}

	// Organic membrane jelly wobble / jagged cosmic rock crags (clamped so SphereMesh faces never invert)
	float safe_wobble = clamp(wobble_amp, 0.0, 0.14);
	if (tier_index > 2.5 && archetype >= 2.5 && archetype < 3.5) {
		float crag = sin(v_local_pos.x * 9.5 + seed * 19.0) * cos(v_local_pos.y * 8.5 - seed * 11.0) * sin(v_local_pos.z * 9.5 + seed * 7.0);
		float facet = cos(v_local_pos.x * 16.0 - v_local_pos.z * 14.0 + seed * 23.0) * 0.35;
		VERTEX += vn * clamp(crag * 0.22 + facet * 0.10, -0.24, 0.26);
	} else if (archetype >= 4.5 && archetype < 5.5) {
		float nuc_bump = sin(v_local_pos.x * 14.0 + phase)
			* cos(v_local_pos.y * 14.0 - phase * 0.7)
			* sin(v_local_pos.z * 14.0 + seed * 12.0) * 0.035;
		VERTEX += vn * nuc_bump;
	} else {
		float wobble_scale = (archetype >= 3.5) ? 0.35 : 0.5;
		float wobble = sin(v_local_pos.x * 5.0 + v_local_pos.z * 5.0 + phase) * (safe_wobble * wobble_scale);
		VERTEX += vn * wobble;
	}
}

void fragment() {
	float n_len = length(NORMAL);
	vec3 N = n_len > 1e-5 ? (NORMAL / n_len) : vec3(0.0, 0.0, 1.0);
	float v_len = length(VIEW);
	vec3 V = v_len > 1e-5 ? (VIEW / v_len) : vec3(0.0, 0.0, 1.0);
	float wn_len = length(v_world_normal);
	vec3 N_world = wn_len > 1e-5 ? (v_world_normal / wn_len) : vec3(0.0, 1.0, 0.0);

	// Fixed top-left 3D key light transformed into view space (fragment NORMAL & VIEW are in view space)
	vec3 L_world = normalize(vec3(-0.45, 0.82, -0.35));
	vec3 L_raw = (VIEW_MATRIX * vec4(L_world, 0.0)).xyz;
	float l_len = length(L_raw);
	vec3 L_view = l_len > 1e-5 ? (L_raw / l_len) : vec3(0.0, 0.7071, 0.7071);

	float ndotv = clamp(dot(N, V), 0.0, 0.9999);
	float one_minus_ndotv = max(1e-4, 1.0 - ndotv);
	float fresnel = pow(one_minus_ndotv, 2.4);

	// 3D Hemisphere Ambient + Dark Underside Self-Shadowing
	float hemi = mix(0.18, 1.0, clamp(N_world.y * 0.5 + 0.5, 0.0, 1.0));
	float ndotl = dot(N, L_view);
	float direct_lit = max(ndotl, 0.0);
	float diff = clamp(ndotl * 0.72 + 0.28, 0.0, 1.0);

	// Crisp 3D Blinn-Phong wet specular highlight
	vec3 H_raw = L_view + V;
	float h_len = length(H_raw);
	vec3 H = h_len > 1e-5 ? (H_raw / h_len) : V;
	float spec = pow(max(dot(N, H), 1e-4), 48.0) * 1.35;

	// Subsurface Scattering (SSS)
	float safe_sss = max(0.0, sss_strength);
	float sss = pow(clamp(dot(V, -L_view + N * 0.5), 1e-4, 1.0), 3.0) * safe_sss;
	float sss_wrap = pow(one_minus_ndotv, 1.5) * safe_sss;

	float seed = v_custom.x;
	float archetype = v_custom.y;
	float strain = clamp(v_custom.z, 0.0, 2.5);
	float inst_alpha = clamp(v_custom.w, 0.0, 1.0);
	float strain_boost = clamp(strain * 0.45, 0.0, 0.90);
	float bio_glow = 1.0 - smoothstep(1.5, 2.8, tier_index);

	vec3 base_rgb = max(COLOR.rgb, vec3(0.05));
	vec3 nucleus_color = base_rgb * 0.52;
	vec3 cytoplasm_color = mix(base_rgb, primary_light_color, 0.30);
	vec3 inner_emission = vec3(0.0);
	float alpha_base = 0.88;
	float spec_scale = 1.0;

	if (archetype < 0.5) {
		// Mitochondria / Organelle: folded glowing cristae ribs across local X
		float cristae = pow(max(1e-4, 0.5 + 0.5 * sin(v_local_pos.x * 24.0 + seed * 12.0 + sin(v_local_pos.z * 14.0))), 3.0);
		inner_emission = mix(base_rgb, vec3(0.55, 1.0, 0.88), 0.45) * (cristae * 0.72 * ndotv);
		alpha_base = 0.94;
	} else if (archetype < 1.5) {
		// Nutrient Vesicle / Lysosome / Vacuole: glassy bubble with suspended inner nucleolus core
		float core = smoothstep(0.62, 0.98, ndotv);
		inner_emission = mix(base_rgb, vec3(0.85, 1.0, 0.96), 0.55) * (core * 0.85);
		alpha_base = 0.80;
		spec_scale = 1.18;
	} else if (archetype < 2.5) {
		// Viral Capsid / Flagellated Protozoa / Crystal: faceted ribs + bright capsid core
		float ribs = pow(max(1e-4, 0.5 + 0.5 * cos(v_local_pos.x * 16.0) * cos(v_local_pos.z * 16.0)), 2.0);
		inner_emission = mix(base_rgb, vec3(0.70, 0.96, 1.0), 0.50) * (ribs * 0.65);
		alpha_base = 0.92;
		spec_scale = 1.15;
	} else if (archetype < 3.5) {
		if (tier_index > 2.5) {
			// Dark charcoal/obsidian cosmic asteroid rock with subtle cold rim highlight
			float crack = sin(v_local_pos.x * 15.0 + seed * 17.0) * cos(v_local_pos.z * 13.0 - seed * 9.0);
			nucleus_color = base_rgb * (0.36 + 0.18 * crack);
			cytoplasm_color = mix(base_rgb * 0.55, vec3(0.22, 0.45, 0.65), 0.35);
			inner_emission = vec3(0.0);
			alpha_base = 0.98;
			spec_scale = 0.22;
		} else {
			// Bacteria / Bacilli: stippled glowing ribosomes + bright membrane wall
			float ribo = pow(max(1e-4, 0.5 + 0.5 * sin(v_local_pos.x * 28.0 + seed * 20.0) * sin(v_local_pos.z * 26.0 - seed * 14.0)), 3.0);
			inner_emission = mix(base_rgb, primary_light_color, 0.40) * (ribo * 0.65);
			alpha_base = 0.94;
		}
	} else if (archetype < 4.5) {
		// Translucent Outer Cytoplasm Membrane (Mitotic Leviathan dome / Tethered super-cell):
		// Glassy translucent gelatinous shell so inner 3D pink nucleus + orbiting organelles shine through
		cytoplasm_color = mix(vec3(0.20, 0.88, 0.84), primary_light_color, 0.38);
		nucleus_color = cytoplasm_color * 0.48;
		float membrane_waves = pow(max(1e-4, 0.5 + 0.5 * sin(v_local_pos.x * 12.0 + TIME * 0.9 + seed * 6.28) * cos(v_local_pos.z * 12.0 - TIME * 0.7)), 3.0);
		inner_emission = cytoplasm_color * (membrane_waves * 0.22);
		alpha_base = 0.26;
		spec_scale = 1.30;
	} else if (archetype >= 5.5) {
		// Solid Apex / Hazard body (archetype 6.0): opaque banded sphere with an emissive core and rim glow.
		// Hue comes from instance COLOR (palette chosen in MultiMeshBridge).
		float bands = 0.5 + 0.5 * sin(v_local_pos.y * 22.0 + sin(v_local_pos.x * 7.0 + seed * 6.28318) * 0.9 + TIME * 0.35);
		float core = smoothstep(0.55, 0.98, ndotv);
		nucleus_color = base_rgb * (0.55 + 0.35 * bands);
		cytoplasm_color = mix(base_rgb, primary_light_color, 0.18);
		inner_emission = mix(base_rgb, vec3(1.0, 0.86, 0.62), 0.45) * (core * (0.55 + 0.35 * bands));
		alpha_base = 0.98;
		spec_scale = 1.10;
	} else {
		// Raised 3D Inner Nucleus (Mitotic Leviathan core): bumped chromatin sphere with internal glow
		float chrom = pow(max(1e-4, 0.5 + 0.5 * sin(v_local_pos.x * 18.0 + v_local_pos.y * 14.0 + TIME * 0.8) * cos(v_local_pos.z * 18.0 - TIME * 0.6)), 2.0);
		nucleus_color = base_rgb * 0.78;
		cytoplasm_color = mix(base_rgb, vec3(1.0, 0.68, 0.92), 0.45);
		inner_emission = mix(base_rgb, vec3(1.0, 0.52, 0.86), 0.40) * (0.45 + 0.55 * chrom);
		alpha_base = 0.98;
		spec_scale = 1.15;
	}

	float rock_dim = (tier_index > 2.5 && archetype >= 2.5 && archetype < 3.5) ? 0.18 : 1.0;
	vec3 base_col = mix(nucleus_color, cytoplasm_color, fresnel);
	vec3 shaded_col = base_col * hemi * (0.20 + 0.85 * diff);
	vec3 rim_glow = mix(cytoplasm_color, primary_light_color, 0.55) * (fresnel * (0.28 + 0.82 * rock_dim + bio_glow * 0.55 + strain_boost) * (0.35 + 0.65 * hemi));
	vec3 sss_core = base_rgb * (sss * 0.90 + sss_wrap * 0.35 * (0.35 + 0.65 * direct_lit)) * rock_dim;
	vec3 wet_spec = mix(vec3(1.0), primary_light_color, 0.15) * (spec * spec_scale);

	float final_alpha = (archetype >= 3.5 && archetype < 4.5)
		? mix(alpha_base, 0.78, fresnel)
		: clamp(alpha_base + fresnel * (1.0 - alpha_base), 0.0, 1.0);

	ALBEDO = shaded_col;
	EMISSION = shaded_col * (0.22 * rock_dim) + rim_glow + sss_core + inner_emission * (0.40 + 0.60 * hemi) + wet_spec;
	ROUGHNESS = mix(0.84, 0.16, rock_dim);
	SPECULAR = mix(0.35, 0.85, rock_dim);
	ALPHA = clamp(final_alpha, 0.0, 1.0) * clamp(layer_alpha, 0.0, 1.0) * inst_alpha;
}
