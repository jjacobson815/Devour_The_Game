shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, shadows_disabled;

// Tier 2 abyssal depth backdrop (opaque pass so gravitational_lensing screen_tex captures and warps it).
uniform vec3 tier_color : source_color = vec3(0.1, 0.5, 1.0);
uniform vec3 deep_abyss : source_color = vec3(0.004, 0.012, 0.032);
uniform vec3 shelf_teal : source_color = vec3(0.035, 0.16, 0.30);
uniform float grid_scale = 55.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float glow = 1.0;
uniform float contour_strength = 0.28;
uniform vec2 focus = vec2(0.0);

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453);
}

float abyssal_caustics(vec2 uv) {
	vec2 c1 = uv * 0.065 + vec2(TIME * 0.09, TIME * 0.06);
	vec2 c2 = uv * 0.095 - vec2(TIME * 0.07, -TIME * 0.10);
	float w1 = sin(c1.x + sin(c1.y + TIME * 0.35));
	float w2 = cos(c2.y + cos(c2.x + TIME * 0.28));
	float wave = sin(w1 * 2.4 + w2 * 2.4 + TIME * 0.45);
	return pow(0.5 + 0.5 * wave, 2.6);
}

float trench_contour(vec2 p, out float contour_ridge) {
	float trench_axis = p.x * 0.68 - p.y * 0.72 + sin(p.y * 0.0045) * 110.0 + cos(p.x * 0.0035) * 65.0;
	float depth = smoothstep(140.0, 680.0, abs(trench_axis));
	contour_ridge = 1.0 - smoothstep(0.0, 0.085, abs(fract(abs(trench_axis) / 115.0) - 0.5));
	return mix(0.08, 0.92, depth);
}

void fragment() {
	vec2 world_p = (UV - vec2(0.5)) * 8000.0;
	vec2 parallax_p = world_p - focus * 0.25;

	float ridge = 0.0;
	float bathymetry = trench_contour(parallax_p, ridge);
	vec3 base = mix(deep_abyss, shelf_teal, bathymetry);
	base += vec3(0.08, 0.42, 0.68) * (ridge * contour_strength);

	// Dual-scale refracting oceanic caustics
	float c_broad = abyssal_caustics(parallax_p * 0.011);
	float c_fine = abyssal_caustics((world_p - focus * 0.45) * 0.022 + vec2(11.3, 4.7));
	float caustic_val = c_broad * 0.65 + c_fine * 0.55;

	// Bioluminescent thermal plumes along trench shelf
	float plume_mask = exp(-pow(abs(bathymetry - 0.35) * 5.0, 2.0));
	float thermal = pow(0.5 + 0.5 * sin(parallax_p.x * 0.018 + parallax_p.y * 0.014 - TIME * 0.7), 3.0) * plume_mask;

	// Drifting marine snow particulates
	vec2 p_snow = (world_p - focus * 0.55) + vec2(TIME * 5.0, TIME * 11.0);
	vec2 snow_grid = p_snow / 135.0;
	vec2 snow_id = floor(snow_grid);
	vec2 snow_f = fract(snow_grid) - 0.5;
	vec2 snow_h = hash2(snow_id);
	vec2 snow_jitter = (snow_h - 0.5) * 0.65;
	float snow_d = length(snow_f - snow_jitter);
	float snow = smoothstep(0.075 * (0.5 + 0.5 * snow_h.x), 0.0, snow_d) * (0.4 + 0.6 * sin(TIME * 2.4 + snow_h.y * 6.283)) * step(0.35, snow_h.x);

	vec3 col = base;
	col += tier_color * (caustic_val * 0.42) * glow;
	col += vec3(0.15, 0.85, 0.95) * (thermal * 0.32) * glow;
	col += vec3(0.65, 0.92, 1.0) * (snow * 0.65) * glow;

	ALBEDO = col * layer_alpha;
}
