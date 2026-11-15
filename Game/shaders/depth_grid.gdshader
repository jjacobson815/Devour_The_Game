shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// Tier 1: Primordial Cellular Matrix biological fluid backdrop (#040E0F, #05201A, #0B3029),
// out-of-focus background cells, extracellular matrix / cytoskeleton fiber web, and molecular noise.
// Tiers 2-5 retain the deep-space parallax starfield and nebula lanes.
uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 base_color : source_color = vec3(0.016, 0.055, 0.059);
uniform float grid_scale = 40.0;
uniform float line_width : hint_range(0.001, 0.2) = 0.03;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float glow = 1.0;
uniform vec2 focus = vec2(0.0);
uniform float tier_index = 1.0;
uniform float aqueous_factor : hint_range(0.0, 1.0) = 1.0;

varying vec3 v_world_pos;

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123);
}

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453123);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash(i);
	float b = hash(i + vec2(1.0, 0.0));
	float c = hash(i + vec2(0.0, 1.0));
	float d = hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float amp = 0.5;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int k = 0; k < 4; k++) {
		v += amp * value_noise(p);
		p = rot * p * 2.04;
		amp *= 0.5;
	}
	return v;
}

// Voronoi edge distance & nodal proximity for extracellular matrix / cytoskeleton strands
void voronoi_web(vec2 p, float cell_size, float warp_amt, out float edge_dist, out float node_prox, out float cell_id) {
	vec2 wp = p / cell_size;
	wp += (vec2(value_noise(wp * 0.7 + vec2(1.3, 4.7)), value_noise(wp * 0.7 - vec2(3.1, 2.2))) - 0.5) * warp_amt;
	vec2 n = floor(wp);
	vec2 f = fract(wp);

	vec2 mr = vec2(0.0);
	vec2 mg = vec2(0.0);
	float md = 8.0;
	float cid = 0.0;

	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 g = vec2(float(i), float(j));
			vec2 o = hash2(n + g);
			o = 0.5 + 0.42 * sin(TIME * 0.18 + 6.2831 * o);
			vec2 r = g + o - f;
			float d = dot(r, r);
			if (d < md) {
				md = d;
				mr = r;
				mg = g;
				cid = hash(n + g);
			}
		}
	}

	float md_edge = 8.0;
	float md2 = 8.0;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 g = mg + vec2(float(i), float(j));
			vec2 o = hash2(n + g);
			o = 0.5 + 0.42 * sin(TIME * 0.18 + 6.2831 * o);
			vec2 r = g + o - f;
			float d2 = dot(r, r);
			if (d2 < md2 && dot(mr - r, mr - r) > 1e-5) {
				md2 = d2;
				float ed = dot(0.5 * (mr + r), normalize(r - mr));
				md_edge = min(md_edge, ed);
			}
		}
	}

	edge_dist = max(0.0, md_edge);
	node_prox = 1.0 - smoothstep(0.04, 0.45, sqrt(md2) - sqrt(md));
	cell_id = cid;
}

// Blurred out-of-focus background cells suspended in cytoplasmic fluid
float bokeh_cell_layer(vec2 p, float cell_size, float density) {
	vec2 grid = p / cell_size;
	vec2 id = floor(grid);
	vec2 local = fract(grid) - 0.5;
	vec2 rnd = hash2(id);
	if (rnd.x < density) return 0.0;
	vec2 drift = vec2(sin(TIME * 0.25 + rnd.y * 6.28), cos(TIME * 0.21 + rnd.x * 6.28)) * 0.06;
	vec2 dvec = local - (rnd - 0.5) * 0.48 + drift;
	float radius = mix(0.14, 0.30, fract(rnd.x * 17.3));
	float dist = length(dvec);
	float body = (1.0 - smoothstep(radius - 0.04, radius + 0.10, dist)) * 0.35;
	float membrane = exp(-pow((dist - radius) / 0.065, 2.0)) * 0.72;
	float nucleus = exp(-dot(dvec - (rnd - 0.5) * 0.08, dvec - (rnd - 0.5) * 0.08) / (radius * radius * 0.18)) * 0.55;
	return (body + membrane + nucleus) * smoothstep(density, 1.0, rnd.x);
}

// Suspended microscopic particulate matter & Brownian molecular noise
float molecular_speckles(vec2 p, float cell_size, float density, out vec3 tint) {
	vec2 grid = p / cell_size;
	vec2 id = floor(grid);
	vec2 local = fract(grid) - 0.5;
	vec2 rnd = hash2(id);
	tint = mix(vec3(0.24, 0.85, 0.72), vec3(0.55, 0.96, 0.92), rnd.y);
	if (rnd.x < density) return 0.0;
	vec2 brownian = vec2(sin(TIME * (0.9 + rnd.y) + rnd.x * 30.0), cos(TIME * (0.8 + rnd.x) + rnd.y * 25.0)) * 0.12;
	float d = length(local - (rnd - 0.5) * 0.55 + brownian);
	float sz = mix(0.025, 0.065, fract(rnd.y * 31.7));
	float pulse = 0.65 + 0.35 * sin(TIME * (1.2 + rnd.x * 2.0) + rnd.y * 19.0);
	return (1.0 - smoothstep(sz * 0.2, sz * 1.9, d)) * pulse * smoothstep(density, 1.0, rnd.x);
}

// Hexagonal extracellular matrix membrane distance to cell border
float hex_membrane_edge(vec2 p, float scale) {
	vec2 q = p / max(scale, 1.0);
	vec2 s = vec2(1.0, 1.7320508);
	vec2 a = mod(q, s) - s * 0.5;
	vec2 b = mod(q - s * 0.5, s) - s * 0.5;
	vec2 gv = dot(a, a) < dot(b, b) ? a : b;
	float hex_d = max(abs(gv.x), dot(abs(gv), normalize(s)));
	return max(0.0, 0.5 - hex_d);
}

float star_layer(vec2 p, float cell_size, float density, float min_sz, float max_sz, float flare_amt, out vec3 tint) {
	vec2 grid = p / cell_size;
	vec2 id = floor(grid);
	vec2 local = fract(grid) - 0.5;
	vec2 rnd = hash2(id);
	vec3 cool_star = vec3(0.62, 0.80, 1.0);
	vec3 neutral_star = vec3(0.95, 0.96, 1.0);
	vec3 warm_star = vec3(1.0, 0.82, 0.58);
	tint = rnd.y < 0.45 ? mix(cool_star, neutral_star, rnd.y / 0.45) : mix(neutral_star, warm_star, (rnd.y - 0.45) / 0.55);
	if (rnd.x < density) return 0.0;
	vec2 offset = (rnd - 0.5) * 0.68;
	vec2 dvec = local - offset;
	float dist = length(dvec);
	float twinkle = 0.72 + 0.28 * sin(TIME * (0.9 + rnd.y * 2.2) + rnd.x * 62.83);
	float size = mix(min_sz, max_sz, fract(rnd.x * 23.17));
	float core = exp(-dist * dist / (size * size * 0.14));
	float cross_flare = (exp(-abs(dvec.x) * 72.0) * exp(-abs(dvec.y) * 14.0)
	                   + exp(-abs(dvec.y) * 72.0) * exp(-abs(dvec.x) * 14.0)) * flare_amt;
	float bright = smoothstep(density, 1.0, rnd.x);
	return (core + cross_flare * bright) * twinkle * (0.45 + 0.55 * bright);
}

void fragment() {
	vec2 world_p = (UV - vec2(0.5)) * 8000.0;
	float bio_mix = 1.0 - smoothstep(1.25, 2.0, tier_index);

	vec3 col = vec3(0.0);

	if (bio_mix > 0.001) {
		// 1. Dark biological fluid layers: obsidian (#040E0F), abyssal navy, forest green (#05201A), bioluminescent teal (#0B3029)
		vec2 fluid_uv1 = (world_p - focus * 0.22) * 0.0018 + vec2(TIME * 0.012, -TIME * 0.008);
		vec2 fluid_uv2 = (world_p - focus * 0.40) * 0.0036 - vec2(TIME * 0.009, TIME * 0.014);
		float flow1 = fbm(fluid_uv1);
		float flow2 = fbm(fluid_uv2 + vec2(flow1 * 0.85, -flow1 * 0.55));
		float caustic = pow(clamp(sin((flow1 - flow2) * 7.5 + TIME * 0.35) * 0.5 + 0.5, 0.0, 1.0), 3.0);

		vec3 obsidian = vec3(0.016, 0.055, 0.059);       // #040E0F
		vec3 deep_navy = vec3(0.012, 0.036, 0.068);      // Deep abyssal navy
		vec3 forest_green = vec3(0.020, 0.125, 0.102);   // #05201A
		vec3 bio_teal = vec3(0.043, 0.188, 0.161);       // #0B3029

		vec3 bio_bg = mix(deep_navy, obsidian, smoothstep(0.25, 0.72, flow1));
		bio_bg = mix(bio_bg, forest_green, smoothstep(0.40, 0.82, flow1 * 0.65 + flow2 * 0.35));
		bio_bg += bio_teal * (smoothstep(0.45, 0.88, flow2) * 0.85 + caustic * 0.28);

		// 2. Out-of-focus background cells & cytoplasmic lens pockets
		float bokeh_far = bokeh_cell_layer(world_p - focus * 0.28 + vec2(31.0, -47.0), 210.0, 0.56);
		float bokeh_mid = bokeh_cell_layer(world_p - focus * 0.52 + vec2(-84.0, 29.0), 310.0, 0.68);
		bio_bg += vec3(0.035, 0.175, 0.145) * bokeh_far * 0.55;
		bio_bg += vec3(0.055, 0.245, 0.215) * bokeh_mid * 0.45;

		// 3. Organic Micro-Matrix Fiber Grid (Extracellular Matrix / Cytoskeleton Strands)
		float bend_phase = fbm((world_p - focus * 0.5) * 0.0025 + vec2(TIME * 0.015));
		vec2 bent_p1 = (world_p - focus * 0.42) + (vec2(flow1, flow2) - 0.5) * 28.0;
		vec2 bent_p2 = (world_p - focus * 0.72) + (vec2(bend_phase, flow1) - 0.5) * 18.0;

		float edge1, node1, cid1;
		float edge2, node2, cid2;
		voronoi_web(bent_p1, max(grid_scale * 4.2, 130.0), 0.38, edge1, node1, cid1);
		voronoi_web(bent_p2 + vec2(43.2, -19.7), max(grid_scale * 2.4, 78.0), 0.48, edge2, node2, cid2);

		float thick_strand = exp(-edge1 * edge1 * 240.0) * (0.45 + 0.55 * hash(vec2(cid1, 3.1)));
		float halo_strand = exp(-edge1 * edge1 * 36.0) * 0.24;
		float fine_strand = exp(-edge2 * edge2 * 380.0) * 0.36;
		float junction_glow = (node1 * thick_strand * 0.9 + node2 * fine_strand * 0.6) * 0.65;

		vec3 strand_col = mix(vec3(0.05, 0.32, 0.28), vec3(0.16, 0.78, 0.72), clamp(thick_strand + junction_glow, 0.0, 1.0));
		bio_bg += strand_col * (thick_strand * 0.85 + halo_strand * 1.25 + fine_strand * 0.55 + junction_glow * 0.75) * glow;

		// 4. Molecular noise: suspended microscopic particulates & wet-lens refractive shimmer + subtle film grain
		vec3 sp_tint_a, sp_tint_b;
		float sp_a = molecular_speckles(world_p - focus * 0.62 + vec2(sin(TIME * 0.2) * 8.0), 54.0, 0.68, sp_tint_a);
		float sp_b = molecular_speckles(world_p - focus * 0.88 + vec2(17.5, -23.1), 92.0, 0.78, sp_tint_b);
		bio_bg += sp_tint_a * (sp_a * 0.38) * glow;
		bio_bg += sp_tint_b * (sp_b * 0.52) * glow;

		// Subtle wet microscopic film grain
		float grain = (hash(world_p * 0.65 + vec2(fract(TIME * 3.7) * 97.0, fract(TIME * 2.3) * 53.0)) - 0.5) * 0.018;
		bio_bg += vec3(grain * 0.6, grain, grain * 0.9);

		col += bio_bg * bio_mix;
	}

	if (bio_mix < 0.999) {
		float cosmic_mix = 1.0 - bio_mix;
		vec2 neb_p = (world_p - focus * 0.30) * 0.00125;
		float n1 = fbm(neb_p + vec2(0.0, TIME * 0.004));
		float n2 = fbm(neb_p * 1.95 - vec2(n1 * 1.15, TIME * 0.003));
		float dust_lane = smoothstep(0.38, 0.80, n1);
		float filament = pow(clamp(n2, 0.0, 1.0), 2.3) * smoothstep(0.30, 0.75, n1);

		float is_cosmic = smoothstep(2.0, 3.0, tier_index);
		vec3 abyssal_primary = vec3(0.014, 0.042, 0.095);
		vec3 abyssal_accent = vec3(0.024, 0.085, 0.145);
		vec3 cosmic_indigo = vec3(0.032, 0.020, 0.085);
		vec3 cosmic_warm = vec3(0.14, 0.07, 0.025);

		vec3 neb_cool = mix(abyssal_primary, cosmic_indigo, is_cosmic);
		vec3 neb_warm = mix(abyssal_accent, cosmic_warm, is_cosmic);
		vec3 nebula = neb_cool * dust_lane * 0.65 + neb_warm * filament * 0.55;

		vec3 tint_far, tint_mid, tint_near;
		float s_far = star_layer(world_p - focus * 0.15, 72.0, 0.58, 0.018, 0.042, 0.0, tint_far);
		float s_mid = star_layer(world_p - focus * 0.45 + vec2(27.3, -14.8), 140.0, 0.74, 0.022, 0.056, 0.16, tint_mid);
		float s_near = star_layer(world_p - focus * 1.0 + vec2(-63.1, 39.4), 255.0, 0.84, 0.026, 0.072, 0.42, tint_near);

		vec2 g = (world_p - focus * 0.15) / (grid_scale * 2.4);
		vec2 gf = abs(fract(g) - 0.5);
		float line = smoothstep(0.5 - line_width * 0.35, 0.5, max(gf.x, gf.y));
		float grid_contrib = clamp(line * 0.035, 0.0, 0.05);

		vec3 cosmic_col = vec3(0.015, 0.02, 0.045) + nebula * glow;
		cosmic_col += mix(vec3(0.16, 0.28, 0.46), tier_color, 0.22) * grid_contrib * glow;
		cosmic_col += tint_far * (s_far * 0.55) * glow;
		cosmic_col += tint_mid * (s_mid * 0.85) * glow;
		cosmic_col += tint_near * (s_near * 1.15) * glow;

		col += cosmic_col * cosmic_mix;
	}

	if (aqueous_factor > 0.001) {
		// Dual-scrolling sinusoidal & Voronoi underwater caustic ripples
		vec2 c_uv1 = (world_p - focus * 0.36) * 0.0065 + vec2(TIME * 0.08, -TIME * 0.06);
		vec2 c_uv2 = (world_p - focus * 0.48) * 0.0085 + vec2(-TIME * 0.07, TIME * 0.09);
		float wave_a = sin(c_uv1.x * 3.1 + sin(c_uv1.y * 2.7 + TIME * 0.4)) * cos(c_uv1.y * 2.9 - TIME * 0.35);
		float wave_b = sin(c_uv2.x * 2.6 - cos(c_uv2.y * 3.3 - TIME * 0.3)) * cos(c_uv2.y * 2.4 + TIME * 0.42);
		float caustic_ripples = pow(clamp(0.5 + 0.5 * (wave_a * 0.55 + wave_b * 0.45), 0.0, 1.0), 3.0);

		float c_edge, c_node, c_cid;
		voronoi_web(world_p - focus * 0.38 + vec2(TIME * 12.0, -TIME * 9.0), 155.0, 0.42, c_edge, c_node, c_cid);
		float voronoi_caustic = exp(-c_edge * c_edge * 95.0) * (0.5 + 0.5 * caustic_ripples);

		// Multi-layer 3D parallax occlusion sunken hexagonal extracellular matrix pit
		vec3 cam_world = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
		vec3 to_cam = cam_world - v_world_pos;
		vec3 view_dir_world = to_cam / max(length(to_cam), 1e-4);
		vec2 parallax_dir = view_dir_world.xz / max(abs(view_dir_world.y), 0.35);

		float hex_scale = max(grid_scale * 3.0, 96.0);
		float pit_depth = hex_scale * 0.36;
		vec2 hex_base_p = world_p - focus * 0.45;

		vec3 aq_tint = mix(tier_color, vec3(0.16, 0.92, 0.96), 0.55);
		vec3 deep_navy_tint = vec3(0.035, 0.30, 0.54);
		vec3 hex_accum = vec3(0.0);
		float pit_visibility = 1.0;

		for (int layer = 0; layer < 3; layer++) {
			float flayer = float(layer);
			float depth = flayer * 0.5; // 0.0, 0.5, 1.0
			float absorb = exp(-flayer * 0.75);

			vec2 layer_p = hex_base_p - parallax_dir * (depth * pit_depth);
			float hex_edge = hex_membrane_edge(layer_p, hex_scale);

			float rim_sharpness = mix(320.0, 190.0, depth);
			float hex_core = exp(-hex_edge * hex_edge * rim_sharpness);
			float hex_halo = exp(-hex_edge * hex_edge * 42.0) * (0.36 - depth * 0.14);
			float pit_caustic = smoothstep(0.02, 0.36, hex_edge) * caustic_ripples * (0.12 + 0.18 * depth);

			vec3 layer_col = mix(deep_navy_tint, aq_tint, absorb);
			float caustic_mod = 0.55 + 0.45 * caustic_ripples;
			float layer_energy = (hex_core * 0.78 * caustic_mod + hex_halo * 0.30 + pit_caustic) * absorb;

			hex_accum += layer_col * layer_energy * pit_visibility;
			pit_visibility *= smoothstep(0.012, 0.085, hex_edge);
		}

		vec3 aq_overlay = (aq_tint * (caustic_ripples * 0.24 + voronoi_caustic * 0.44) + hex_accum) * glow;
		col += aq_overlay * aqueous_factor;
	}

	ALBEDO = col * layer_alpha;
}
