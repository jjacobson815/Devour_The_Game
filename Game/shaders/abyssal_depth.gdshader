shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// Tier 2 abyssal depth backdrop. Deep bathymetric ocean rift gradient,
// refracting underwater light caustics, and drifting marine snow particles.
uniform vec3 tier_color : source_color = vec3(0.1, 0.5, 1.0);
uniform vec3 deep_abyss : source_color = vec3(0.003, 0.008, 0.022);
uniform vec3 shelf_teal : source_color = vec3(0.025, 0.12, 0.22);
uniform float grid_scale = 55.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float glow = 1.0;
uniform vec2 focus = vec2(0.0);

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453);
}

float abyssal_caustics(vec2 uv) {
	vec2 c1 = uv * 0.06 + vec2(TIME * 0.08, TIME * 0.05);
	vec2 c2 = uv * 0.09 - vec2(TIME * 0.06, -TIME * 0.09);
	float w1 = sin(c1.x + sin(c1.y + TIME * 0.3));
	float w2 = cos(c2.y + cos(c2.x + TIME * 0.25));
	float wave = sin(w1 * 2.2 + w2 * 2.2 + TIME * 0.4);
	return pow(0.5 + 0.5 * wave, 3.0);
}

float trench_contour(vec2 p) {
	// Sinusoidal bathymetric depth rift
	float trench_axis = p.x * 0.7 - p.y * 0.7 + sin(p.y * 0.005) * 80.0;
	float depth = smoothstep(120.0, 600.0, abs(trench_axis));
	float contour_lines = smoothstep(0.08, 0.0, abs(fract(abs(trench_axis) / 120.0) - 0.5));
	return mix(0.15, 0.85, depth) + contour_lines * 0.15;
}

void fragment() {
	vec2 p = (UV - vec2(0.5)) * 8000.0 + focus;

	// Bathymetric depth gradient
	float bathymetry = trench_contour(p);
	vec3 base = mix(deep_abyss, shelf_teal, bathymetry);

	// Light caustics
	float caustic_val = abyssal_caustics(p * 0.012);

	// Drifting marine snow particulates at 0.4 parallax
	vec2 p_snow = (UV - vec2(0.5)) * 8000.0 * 0.4 + focus * 0.4 + vec2(TIME * 4.0, TIME * 9.0);
	vec2 snow_grid = p_snow / 140.0;
	vec2 snow_id = floor(snow_grid);
	vec2 snow_f = fract(snow_grid) - 0.5;
	vec2 snow_h = hash2(snow_id);
	vec2 snow_jitter = (snow_h - 0.5) * 0.6;
	float snow_d = length(snow_f - snow_jitter);
	float snow = smoothstep(0.08 * (0.5 + 0.5 * snow_h.x), 0.0, snow_d) * (0.35 + 0.65 * sin(TIME * 2.5 + snow_h.y * 6.28));

	vec3 col = base;
	col += tier_color * (caustic_val * 0.35);
	col += vec3(0.6, 0.85, 1.0) * (snow * 0.45);

	ALBEDO = col * glow;
	ALPHA = layer_alpha;
}
