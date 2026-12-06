shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// Deep Abyssal-Indigo Void (#050712 -> #0b1026) with volumetric teal/violet nebula clouds,
// warm lower-right spore-dust cloud, crisp starfield, and glowing micro-spore bokeh.
uniform vec3 tier_color : source_color = vec3(0.18, 0.88, 0.92);
uniform vec3 base_color : source_color = vec3(0.018, 0.024, 0.068);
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

float star_layer(vec2 p, float cell_size, float density, float min_sz, float max_sz, float flare_amt, out vec3 tint) {
	vec2 grid = p / cell_size;
	vec2 id = floor(grid);
	vec2 local = fract(grid) - 0.5;
	vec2 rnd = hash2(id);
	vec3 cyan_spore = vec3(0.28, 0.92, 1.0);
	vec3 emerald_spore = vec3(0.22, 0.96, 0.68);
	vec3 violet_spore = vec3(0.68, 0.44, 1.0);
	vec3 warm_star = vec3(1.0, 0.86, 0.65);
	if (rnd.y < 0.35) tint = mix(cyan_spore, emerald_spore, rnd.y / 0.35);
	else if (rnd.y < 0.70) tint = mix(cyan_spore, violet_spore, (rnd.y - 0.35) / 0.35);
	else tint = mix(vec3(0.88, 0.94, 1.0), warm_star, (rnd.y - 0.70) / 0.30);

	if (rnd.x < density) return 0.0;
	vec2 offset = (rnd - 0.5) * 0.70;
	vec2 dvec = local - offset;
	float dist = length(dvec);
	float twinkle = 0.74 + 0.26 * sin(TIME * (0.9 + rnd.y * 2.0) + rnd.x * 62.83);
	float size = mix(min_sz, max_sz, fract(rnd.x * 23.17));
	float core = exp(-dist * dist / (size * size * 0.16));
	float cross_flare = (exp(-abs(dvec.x) * 72.0) * exp(-abs(dvec.y) * 14.0)
	                   + exp(-abs(dvec.y) * 72.0) * exp(-abs(dvec.x) * 14.0)) * flare_amt;
	float bright = smoothstep(density, 1.0, rnd.x);
	return (core + cross_flare * bright) * twinkle * (0.50 + 0.50 * bright);
}

float bokeh_spore_layer(vec2 p, float cell_size, float density, out vec3 tint) {
	vec2 grid = p / cell_size;
	vec2 id = floor(grid);
	vec2 local = fract(grid) - 0.5;
	vec2 rnd = hash2(id);
	tint = rnd.y < 0.45
		? mix(vec3(0.16, 0.86, 0.92), vec3(0.22, 0.96, 0.66), rnd.y / 0.45)
		: mix(vec3(0.55, 0.38, 1.0), vec3(0.28, 0.78, 1.0), (rnd.y - 0.45) / 0.55);
	if (rnd.x < density) return 0.0;
	vec2 drift = vec2(sin(TIME * 0.25 + rnd.y * 6.28), cos(TIME * 0.21 + rnd.x * 6.28)) * 0.05;
	vec2 dvec = local - (rnd - 0.5) * 0.52 + drift;
	float r = mix(0.06, 0.16, fract(rnd.x * 19.3));
	float dist = length(dvec);
	float disc = smoothstep(r * 1.45, r * 0.25, dist);
	float ring = exp(-pow((dist - r * 0.85) / (r * 0.35), 2.0)) * 0.55;
	return (disc * 0.65 + ring) * smoothstep(density, 1.0, rnd.x);
}

void fragment() {
	vec2 world_p = (UV - vec2(0.5)) * 8000.0;
	vec2 rel_p = world_p - focus * 0.32;

	// 1. Deep Abyssal-Indigo Void base (#050712 -> #0b1026)
	vec3 void_deep = vec3(0.012, 0.016, 0.044);
	vec3 void_indigo = vec3(0.028, 0.042, 0.105);
	vec3 neb_teal = vec3(0.020, 0.145, 0.185);
	vec3 neb_violet = vec3(0.095, 0.042, 0.210);
	vec3 dust_amber = vec3(0.165, 0.115, 0.072);

	float n1 = fbm(rel_p * 0.0014 + vec2(TIME * 0.004, -TIME * 0.003));
	float n2 = fbm(rel_p * 0.0028 - vec2(n1 * 0.9, TIME * 0.005));
	float n3 = fbm(rel_p * 0.0045 + vec2(3.7, -2.1));

	vec3 col = mix(void_deep, void_indigo, smoothstep(0.28, 0.78, n1));
	col += neb_teal * smoothstep(0.42, 0.84, n2) * 0.52;
	col += neb_violet * pow(smoothstep(0.36, 0.82, n1 * 0.6 + n3 * 0.4), 1.6) * 0.55;

	// Soft dusty-amber cloud pocket on lower-right quadrant (like @ideal.jpg)
	vec2 dust_center = focus + vec2(175.0, 155.0);
	float dust_dist = length(world_p - dust_center);
	float dust_cloud = exp(-dust_dist * dust_dist / (220.0 * 220.0)) * smoothstep(0.32, 0.78, n3);
	col += dust_amber * dust_cloud * 0.75;

	// 2. Crisp multi-layer cosmic stars & glowing micro-spores
	vec3 t_far, t_mid, t_near, t_bokeh;
	float s_far = star_layer(world_p - focus * 0.14, 68.0, 0.55, 0.016, 0.038, 0.0, t_far);
	float s_mid = star_layer(world_p - focus * 0.36 + vec2(27.3, -14.8), 135.0, 0.72, 0.020, 0.052, 0.18, t_mid);
	float s_near = star_layer(world_p - focus * 0.68 + vec2(-63.1, 39.4), 240.0, 0.82, 0.024, 0.068, 0.40, t_near);
	float b_spore = bokeh_spore_layer(world_p - focus * 0.52 + vec2(14.0, -32.0), 195.0, 0.72, t_bokeh);

	col += t_far * (s_far * 0.55) * glow;
	col += t_mid * (s_mid * 0.88) * glow;
	col += t_near * (s_near * 1.15) * glow;
	col += t_bokeh * (b_spore * 0.42) * glow;

	// 3. Subtle dark-radial depth vignette around outer arena
	float dist_focus = length(world_p - focus);
	float radial_vig = 1.0 - smoothstep(320.0, 1150.0, dist_focus) * 0.55;
	col *= radial_vig;

	ALBEDO = col * layer_alpha;
}
