shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, shadows_disabled;

// Tier 1 cytoplasm depth backdrop (opaque pass so gravitational_lensing screen_tex captures and warps it).
uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 base_color : source_color = vec3(0.008, 0.025, 0.032);
uniform float grid_scale = 40.0;
uniform float line_width : hint_range(0.001, 0.2) = 0.03;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float glow = 1.0;
uniform vec2 focus = vec2(0.0);

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453);
}

void voronoi_layers(vec2 uv, out float membrane, out float nucleus) {
	vec2 i = floor(uv);
	vec2 f = fract(uv);
	float d1 = 2.0;
	float d2 = 2.0;

	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 g = vec2(float(x), float(y));
			vec2 o = hash2(i + g);
			o = 0.5 + 0.36 * sin(TIME * 0.65 + 6.2831853 * o);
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
	membrane = 1.0 - smoothstep(0.02, 0.16, d2 - d1);
	nucleus = exp(-d1 * d1 * 9.5);
}

float caustics(vec2 uv) {
	vec2 c1 = uv * 0.085 + vec2(TIME * 0.14, TIME * 0.09);
	vec2 c2 = uv * 0.12 - vec2(TIME * 0.10, -TIME * 0.15);
	float w1 = sin(c1.x + sin(c1.y + TIME * 0.45));
	float w2 = cos(c2.y + cos(c2.x + TIME * 0.38));
	float wave = sin(w1 * 2.6 + w2 * 2.6 + TIME * 0.55);
	return pow(0.5 + 0.5 * wave, 2.2);
}

void fragment() {
	vec2 world_p = (UV - vec2(0.5)) * 8000.0;
	vec2 parallax_p = world_p - focus * 0.25;

	// Foreground membrane lattice + soft deep organelle layer
	float mem_fg, nuc_fg;
	voronoi_layers(parallax_p / (grid_scale * 3.8), mem_fg, nuc_fg);

	float mem_bg, nuc_bg;
	voronoi_layers((world_p - focus * 0.55) / (grid_scale * 7.2) + vec2(3.7, -2.1), mem_bg, nuc_bg);

	// Cytoskeleton filament veins for crisp gravitational lensing distortion cues
	vec2 g = parallax_p / (grid_scale * 1.35);
	vec2 gf = abs(fract(g + 0.08 * sin(parallax_p.yx * 0.012 + TIME * 0.4)) - 0.5);
	float filament = (1.0 - smoothstep(0.465, 0.5, max(gf.x, gf.y))) * 0.45;

	// Undulating cytoplasmic caustics
	float caustic_val = caustics(parallax_p * 0.014);

	// Out-of-focus background bokeh plankton motes
	vec2 p_bokeh = (world_p - focus * 0.65) + vec2(TIME * 6.0, TIME * 3.5);
	vec2 bg_grid = p_bokeh / 185.0;
	vec2 bg_id = floor(bg_grid);
	vec2 bg_f = fract(bg_grid) - 0.5;
	vec2 bg_h = hash2(bg_id);
	vec2 bg_jitter = (bg_h - 0.5) * 0.58;
	float bokeh_d = length(bg_f - bg_jitter);
	float bokeh_pulse = 0.45 + 0.55 * sin(TIME * (0.9 + bg_h.x * 1.6) + bg_h.y * 6.2831853);
	float bokeh = smoothstep(0.32, 0.02, bokeh_d) * bokeh_pulse * step(0.45, bg_h.x);

	vec3 wall_col = mix(tier_color, vec3(0.25, 0.95, 0.85), 0.35);
	vec3 nuc_col = vec3(0.45, 0.98, 0.65);
	vec3 bokeh_col = mix(tier_color, vec3(0.35, 0.85, 1.0), bg_h.y);

	vec3 col = base_color;
	col += tier_color * (mem_bg * 0.14 + nuc_bg * 0.08);
	col += wall_col * (mem_fg * 0.28 + filament * 0.18) * glow;
	col += nuc_col * (nuc_fg * 0.22 + caustic_val * 0.14) * glow;
	col += bokeh_col * (bokeh * 0.32) * glow;

	ALBEDO = col * layer_alpha;
}
