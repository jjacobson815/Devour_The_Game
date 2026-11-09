shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// Tier 1 cytoplasm depth backdrop. Soft Voronoi cellular matrix, undulating cytoplasmic caustics,
// and drifting out-of-focus background bokeh cells at 0.35 parallax.
uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 base_color : source_color = vec3(0.01, 0.02, 0.04);
uniform float grid_scale = 40.0;
uniform float line_width : hint_range(0.001, 0.2) = 0.03;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float glow = 1.0;
uniform vec2 focus = vec2(0.0); // world-space camera focus for parallax drift

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453);
}

float voronoi_cell(vec2 uv) {
	vec2 i = floor(uv);
	vec2 f = fract(uv);
	float d1 = 1.0;
	float d2 = 1.0;

	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 g = vec2(float(x), float(y));
			vec2 o = hash2(i + g);
			// Undulating wobble for living tissue
			o = 0.5 + 0.35 * sin(TIME * 0.7 + 6.2831853 * o);
			vec2 r = g + o - f;
			float d = length(r);
			if (d < d1) {
				d2 = d1;
				d1 = d;
			} else if (d < d2) {
				d2 = d;
			}
		}
	}
	float edge = 1.0 - smoothstep(0.03, 0.22, d2 - d1);
	float core = smoothstep(0.7, 0.0, d1) * 0.25;
	return edge * 0.7 + core;
}

float caustics(vec2 uv) {
	vec2 c1 = uv * 0.08 + vec2(TIME * 0.12, TIME * 0.08);
	vec2 c2 = uv * 0.11 - vec2(TIME * 0.09, -TIME * 0.14);
	float w1 = sin(c1.x + sin(c1.y + TIME * 0.4));
	float w2 = cos(c2.y + cos(c2.x + TIME * 0.35));
	float wave = sin(w1 * 2.5 + w2 * 2.5 + TIME * 0.5);
	return pow(0.5 + 0.5 * wave, 2.5);
}

void fragment() {
	vec2 p = (UV - vec2(0.5)) * 8000.0 + focus;

	// Soft 2D Voronoi cellular matrix
	float tissue = voronoi_cell(p / (grid_scale * 3.5));

	// Undulating cytoplasmic caustics
	float caustic_val = caustics(p * 0.015);

	// Out-of-focus background bokeh cells drifting at 0.35 parallax
	vec2 p_bokeh = (UV - vec2(0.5)) * 8000.0 * 0.35 + focus * 0.35 + vec2(TIME * 8.0, TIME * 4.0);
	vec2 bg_grid = p_bokeh / 220.0;
	vec2 bg_id = floor(bg_grid);
	vec2 bg_f = fract(bg_grid) - 0.5;
	vec2 bg_h = hash2(bg_id);
	vec2 bg_jitter = (bg_h - 0.5) * 0.5;
	float bokeh_d = length(bg_f - bg_jitter);
	float bokeh_pulse = 0.5 + 0.5 * sin(TIME * (0.8 + bg_h.x * 1.5) + bg_h.y * 6.2831853);
	float bokeh = smoothstep(0.42, 0.02, bokeh_d) * bokeh_pulse * 0.5;

	vec3 bio_lum = tier_color * (tissue * 0.12 + caustic_val * 0.08 + bokeh * 0.15) * glow;
	vec3 col = base_color + bio_lum;
	ALBEDO = col;
	ALPHA = layer_alpha;
}
