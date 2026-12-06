shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx, fog_disabled;

uniform int tier_index = 1;
uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 albedo_floor : source_color = vec3(0.08, 0.14, 0.16);
uniform vec3 albedo_cliff : source_color = vec3(0.05, 0.07, 0.10);
uniform vec3 albedo_path : source_color = vec3(0.16, 0.22, 0.24);
uniform vec3 rim_color : source_color = vec3(0.22, 0.55, 0.52);
uniform bool show_walls = false;
uniform vec4 wall_color : source_color = vec4(0.18, 0.72, 0.88, 1.0);
uniform bool use_tier1_textures = false;
uniform sampler2D tier1_albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D tier1_normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float tier1_tex_scale = 0.016;
uniform float tier1_iridescence : hint_range(0.0, 2.0) = 1.0;

varying vec3 v_world_pos;
varying vec3 v_world_normal;

vec3 iridescence_palette(float t) {
	// Oil-slick electron-microscopy spectrum: obsidian-violet -> electric cyan -> magenta -> warm gold-ochre
	vec3 a = vec3(0.46, 0.34, 0.62);
	vec3 b = vec3(0.44, 0.42, 0.36);
	vec3 c = vec3(1.0, 1.0, 1.0);
	vec3 d = vec3(0.12, 0.42, 0.78);
	return clamp(a + b * cos(6.28318 * (c * t + d)), 0.0, 1.0);
}

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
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

float fbm(vec2 p) {
	float v = 0.0;
	float amp = 0.5;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int k = 0; k < 4; k++) {
		v += amp * value_noise(p);
		p = rot * p * 2.03;
		amp *= 0.5;
	}
	return v;
}

float cobble_pattern(vec2 p) {
	vec2 g = floor(p);
	vec2 f = fract(p);
	float min_d1 = 8.0;
	float min_d2 = 8.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 off = vec2(float(x), float(y));
			float h1 = hash21(g + off);
			float h2 = hash21(g + off + vec2(17.3, 9.1));
			vec2 pt = off + 0.25 + 0.5 * vec2(h1, h2) - f;
			float d = length(pt);
			if (d < min_d1) {
				min_d2 = min_d1;
				min_d1 = d;
			} else if (d < min_d2) {
				min_d2 = d;
			}
		}
	}
	return smoothstep(0.04, 0.14, min_d2 - min_d1);
}

float voronoi_caustic(vec2 p, float t) {
	vec2 g = floor(p);
	vec2 f = fract(p);
	float min_d1 = 8.0;
	float min_d2 = 8.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 off = vec2(float(x), float(y));
			float h1 = hash21(g + off);
			float h2 = hash21(g + off + vec2(19.7, 43.1));
			vec2 pt = off + 0.5 + 0.36 * sin(t + 6.2831 * vec2(h1, h2)) - f;
			float d = length(pt);
			if (d < min_d1) {
				min_d2 = min_d1;
				min_d1 = d;
			} else if (d < min_d2) {
				min_d2 = d;
			}
		}
	}
	float edge = max(0.0, min_d2 - min_d1);
	return exp(-edge * edge * 52.0);
}

float triplanar_fbm(vec3 p, vec3 blend, float scale) {
	float fx = fbm(p.zy * scale);
	float fy = fbm(p.xz * scale);
	float fz = fbm(p.xy * scale);
	return fx * blend.x + fy * blend.y + fz * blend.z;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 wn = normalize(v_world_normal);
	vec3 blend = pow(abs(wn), vec3(4.0));
	blend /= max(blend.x + blend.y + blend.z, 0.0001);

	float band = COLOR.r;
	float rim_w = COLOR.g;
	float path_w = COLOR.b;
	float crevice_ao = COLOR.a;

	// World-space FBM height & finite-difference normal perturbation
	float n_scale = 0.055;
	float eps = 0.35;
	float h0 = triplanar_fbm(v_world_pos, blend, n_scale);
	float hx = triplanar_fbm(v_world_pos + vec3(eps, 0.0, 0.0), blend, n_scale);
	float hy = triplanar_fbm(v_world_pos + vec3(0.0, eps, 0.0), blend, n_scale);
	float hz = triplanar_fbm(v_world_pos + vec3(0.0, 0.0, eps), blend, n_scale);
	vec3 world_grad = vec3(h0 - hx, h0 - hy, h0 - hz) / eps;

	// Fine micro-detail FBM
	float detail = triplanar_fbm(v_world_pos + vec3(13.7, 5.1, 29.3), blend, 0.22);

	// Slope factor: 0 on flat floor, 1 on vertical cliffs
	float slope = 1.0 - clamp(abs(wn.y), 0.0, 1.0);
	float cliff_w = smoothstep(0.25, 0.65, slope);

	// Stratified horizontal rock/coral bands on cliff faces
	float strata = sin(v_world_pos.y * 1.45 + h0 * 3.8) * 0.5 + 0.5;
	vec3 cliff_col = albedo_cliff * (0.72 + 0.56 * strata) * (0.8 + 0.4 * detail);

	// Floor color modulated by elevation band and organic FBM
	vec3 floor_col = albedo_floor * (0.82 + 0.36 * h0) * mix(0.88, 1.18, band);

	// Cobble/flagstone path & ramp/bridge surfacing
	float cobble = cobble_pattern(v_world_pos.xz * 0.18);
	vec3 path_col = albedo_path * mix(0.62, 1.15, cobble) * (0.9 + 0.2 * detail);

	vec3 base_col = mix(floor_col, path_col, path_w * (1.0 - cliff_w));
	base_col = mix(base_col, cliff_col, cliff_w);

	// Cliff-edge stone/chitin trim highlight
	float trim_mask = clamp(rim_w * (0.65 + 0.35 * detail), 0.0, 1.0);
	base_col = mix(base_col, rim_color * (0.85 + 0.3 * h0), trim_mask * 0.72);

	// Crevice AO darkening
	base_col *= mix(0.32, 1.0, crevice_ao);

	// Subtle bioluminescent/emissive veins in crevices & cliff fissures
	float vein_noise = 1.0 - abs(fbm(v_world_pos.xz * 0.045 + vec2(v_world_pos.y * 0.08)) * 2.0 - 1.0);
	float vein_ridge = pow(clamp(vein_noise, 0.0, 1.0), 6.0);
	float vein_mask = vein_ridge * mix(0.22, 1.0, 1.0 - crevice_ao);
	float tier_boost = (tier_index == 2) ? 1.25 : 1.0;
	vec3 emissive_veins = tier_color * vein_mask * 0.78 * tier_boost + rim_color * trim_mask * 0.22;

	// Perturb view-space normal using world-space FBM gradient
	float bump_strength = mix(0.38, 0.62, cliff_w) * mix(1.0, 0.55, path_w);
	vec3 view_grad = (VIEW_MATRIX * vec4(world_grad * bump_strength, 0.0)).xyz;
	NORMAL = normalize(NORMAL + view_grad);

	// Submerged fluid factor matching ArenaView.ComputeTargetAqueousFactor (Tiers 1-2: 1.0, fading to 0 at Tier 5)
	float aq_factor = clamp(1.0 - max(float(tier_index) - 2.0, 0.0) / 3.0, 0.0, 1.0) * 0.15;

	// Animated submerged Voronoi caustics projected subtly across cliffs
	vec2 c_uv1 = v_world_pos.xz * 0.055 + vec2(v_world_pos.y * 0.036, -v_world_pos.y * 0.030) + vec2(TIME * 0.14, -TIME * 0.10);
	vec2 c_uv2 = v_world_pos.xz * 0.078 + vec2(-v_world_pos.y * 0.032, v_world_pos.y * 0.038) + vec2(-TIME * 0.11, TIME * 0.13);
	float c1 = voronoi_caustic(c_uv1, TIME * 0.90);
	float c2 = voronoi_caustic(c_uv2, -TIME * 0.75);
	float caustic_pattern = pow(clamp(c1 * 0.55 + c2 * 0.45 + c1 * c2 * 0.65, 0.0, 1.4), 1.6);
	float caustic_mask = mix(0.52, 1.0, clamp(wn.y * 0.5 + 0.5, 0.0, 1.0)) * mix(0.35, 1.0, crevice_ao);
	vec3 caustic_tint = mix(tier_color, vec3(0.24, 0.75, 0.92), 0.35);
	vec3 submerged_caustics = caustic_tint * (caustic_pattern * caustic_mask * 0.22) * aq_factor;

	// Top-left directional specular wet sheen in view space
	vec3 view_dir = normalize(VIEW);
	vec3 wet_light_dir = normalize(vec3(-0.55, 0.68, 0.48));
	vec3 wet_half = normalize(wet_light_dir + view_dir);
	float wet_ndoth = clamp(dot(NORMAL, wet_half), 0.0, 1.0);
	float wet_spec = pow(wet_ndoth, 42.0) * 0.65 + pow(wet_ndoth, 10.0) * 0.15;
	float wet_fresnel = pow(1.0 - clamp(dot(NORMAL, view_dir), 0.0, 1.0), 3.0);
	float wet_facing = clamp(dot(NORMAL, wet_light_dir) * 0.5 + 0.5, 0.0, 1.0);
	vec3 wet_sheen_col = mix(vec3(0.35, 0.68, 0.95), caustic_tint, 0.30);
	vec3 wet_sheen = wet_sheen_col * (wet_spec * 0.38 + wet_fresnel * wet_facing * 0.16) * mix(0.45, 1.0, crevice_ao) * aq_factor;

	// Tier 1 Iridescent Electron-Microscopy: reuse already-computed cobble/fbm/detail (0 extra loops!) + thin-film Fresnel iridescence
	vec3 t1_albedo_override = vec3(0.0);
	vec3 t1_irid_emit = vec3(0.0);
	float t1_mix = 0.0;
	if (tier_index == 1 && tier1_iridescence > 0.001) {
		float ndotv = clamp(abs(dot(NORMAL, view_dir)), 0.0, 1.0);
		float t1_fresnel = pow(1.0 - ndotv, 2.2);
		// Reuse existing cobble & vein_ridge — zero additional Voronoi/FBM loops!
		float ridge = clamp((1.0 - cobble) * 0.70 + vein_ridge * 0.45 + detail * 0.25, 0.0, 1.0);
		float irid_phase = t1_fresnel * 1.35 + h0 * 0.85 + detail * 0.40 + v_world_pos.y * 0.02 + TIME * 0.03;
		vec3 irid_col = iridescence_palette(irid_phase);

		if (use_tier1_textures) {
			// Single fast UV fetch (planar XZ on floors, dominant side axis on cliffs) — 2 fetches total instead of 6
			vec2 t_uv = (cliff_w > 0.5)
				? ((blend.x > blend.z) ? v_world_pos.zy : v_world_pos.xy) * tier1_tex_scale
				: v_world_pos.xz * tier1_tex_scale;
			vec3 tex_col = texture(tier1_albedo_tex, t_uv).rgb;
			vec3 n_tex = texture(tier1_normal_tex, t_uv).rgb;
			vec3 n_pert = (n_tex * 2.0 - 1.0) * 0.42;
			NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(n_pert, 0.0)).xyz);
			t1_albedo_override = tex_col * mix(0.45, 1.15, crevice_ao);
			t1_mix = 0.78;
		} else {
			vec3 cavity_col = vec3(0.012, 0.008, 0.030);
			t1_albedo_override = mix(cavity_col, irid_col * 0.44, ridge * (0.55 + 0.45 * crevice_ao));
			t1_mix = 0.58;
		}

		// Crisp oil-slick rim highlights along cliffs, bridge edges, and porous crests
		float sheen_w = clamp(t1_fresnel * 0.62 + ridge * 0.45 + rim_w * 0.55, 0.0, 1.35) * mix(0.35, 1.0, crevice_ao);
		t1_irid_emit = irid_col * sheen_w * 0.34 * tier1_iridescence + vec3(1.0, 0.76, 0.36) * wet_spec * 0.28 * ridge;
	}

	if (show_walls) {
		float v_height = clamp(UV.y, 0.0, 1.0);
		float crest_glow = smoothstep(0.55, 1.0, v_height);
		float fresnel = pow(1.0 - clamp(abs(dot(NORMAL, view_dir)), 0.0, 1.0), 2.4);
		vec3 wall_base = mix(albedo_cliff * 0.65, wall_color.rgb, 0.35 + 0.45 * v_height);
		wall_base *= (0.72 + 0.28 * strata) * (0.78 + 0.22 * detail);
		wall_base = mix(wall_base, rim_color * 0.75, crest_glow * 0.35);
		wall_base = mix(wall_base, t1_albedo_override, t1_mix * 0.80);

		float wall_rim = clamp(crest_glow * 0.55 + fresnel * 0.45, 0.0, 1.0) * max(rim_w, 0.35);
		vec3 wall_emission = mix(wall_color.rgb, tier_color, 0.35) * (wall_rim * 0.36 + vein_ridge * 0.20) + t1_irid_emit * (0.65 + 0.55 * crest_glow);

		float base_rough = mix(0.75, 0.32, crest_glow);
		ALBEDO = wall_base;
		ROUGHNESS = base_rough;
		METALLIC = (tier_index == 1) ? 0.32 : 0.22;
		SPECULAR = 0.62;
		EMISSION = wall_emission;
	} else {
		float base_rough = mix(mix(0.68, 0.42, path_w), 0.78, cliff_w);
		float base_spec = mix(0.38, 0.62, path_w);
		vec3 surface_albedo = mix(base_col, t1_albedo_override, t1_mix);
		ALBEDO = surface_albedo + submerged_caustics * 0.20 + wet_sheen * 0.24;
		ROUGHNESS = (tier_index == 1) ? min(base_rough, 0.54) : base_rough;
		METALLIC = (tier_index == 1) ? 0.24 : 0.08;
		SPECULAR = base_spec;
		EMISSION = emissive_veins * 0.45 + submerged_caustics * 0.25 + wet_sheen * 0.22 + t1_irid_emit;
	}
}
