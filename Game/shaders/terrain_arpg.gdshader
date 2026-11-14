shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform int tier_index = 1;
uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 albedo_floor : source_color = vec3(0.08, 0.14, 0.16);
uniform vec3 albedo_cliff : source_color = vec3(0.05, 0.07, 0.10);
uniform vec3 albedo_path : source_color = vec3(0.16, 0.22, 0.24);
uniform vec3 rim_color : source_color = vec3(0.22, 0.55, 0.52);
uniform bool show_walls = false;
uniform vec4 wall_color : source_color = vec4(0.18, 0.72, 0.88, 1.0);

varying vec3 v_world_pos;
varying vec3 v_world_normal;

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
	float tier_boost = (tier_index == 2) ? 1.15 : 0.85;
	vec3 emissive_veins = tier_color * vein_mask * 0.55 * tier_boost;

	// Perturb view-space normal using world-space FBM gradient
	float bump_strength = mix(0.38, 0.62, cliff_w) * mix(1.0, 0.55, path_w);
	vec3 view_grad = (VIEW_MATRIX * vec4(world_grad * bump_strength, 0.0)).xyz;
	NORMAL = normalize(NORMAL + view_grad);

	if (show_walls) {
		float v_height = clamp(UV.y, 0.0, 1.0);
		float crest_glow = smoothstep(0.60, 1.0, v_height);
		float fresnel = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 2.2);
		vec3 wall_base = mix(albedo_cliff * 0.85, wall_color.rgb, 0.45 + 0.55 * v_height);
		wall_base *= (0.78 + 0.36 * strata) * (0.82 + 0.36 * detail);
		wall_base = mix(wall_base, rim_color * 1.25, crest_glow * 0.55);

		float wall_rim = clamp(crest_glow * 0.85 + fresnel * 0.55, 0.0, 1.0) * max(rim_w, 0.5);
		vec3 wall_emission = mix(wall_color.rgb, tier_color, 0.45) * (wall_rim * 0.95 + vein_ridge * 0.35);

		ALBEDO = wall_base;
		ROUGHNESS = mix(0.75, 0.32, crest_glow);
		METALLIC = 0.12;
		SPECULAR = 0.55;
		EMISSION = wall_emission;
		ALPHA = wall_color.a;
	} else {
		ALBEDO = base_col;
		ROUGHNESS = mix(mix(0.68, 0.45, path_w), 0.85, cliff_w);
		METALLIC = 0.06;
		SPECULAR = mix(0.35, 0.55, path_w);
		EMISSION = emissive_veins;
	}
}
