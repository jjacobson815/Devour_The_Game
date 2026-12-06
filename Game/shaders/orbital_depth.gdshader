shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// Tier 3 Deep Abyssal-Indigo Void (#050712 -> #0b1026) with volumetric nebula clouds,
// faint orbital telemetry arcs, lower-right warm dust cloud, starfield & micro-spore bokeh.
uniform vec3 tier_color : source_color = vec3(0.22, 0.88, 1.0);
uniform vec3 planet_horizon_color : source_color = vec3(0.018, 0.026, 0.072);
uniform vec3 megacity_grid_color : source_color = vec3(0.24, 0.72, 0.96);
uniform vec3 aurora_color : source_color = vec3(0.28, 0.86, 0.98);
uniform float grid_scale = 48.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform vec2 focus = vec2(0.0);
uniform float tier_index = 3.0;
uniform float aqueous_factor : hint_range(0.0, 1.0) = 0.0;

varying vec3 v_world_pos;

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.53);
	return fract(p.x * p.y);
}

vec2 hash2(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453123);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(hash21(i), hash21(i + vec2(1.0, 0.0)), u.x),
		mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), u.x),
		u.y
	);
}

float fbm(vec2 p) {
	float v = 0.0;
	float amp = 0.5;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int k = 0; k < 4; k++) {
		v += amp * vnoise(p);
		p = rot * p * 2.03;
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
	vec2 world_p = v_world_pos.xz;
	vec2 p = world_p - focus * 0.28;

	// 1. Deep abyssal-indigo void (#040610 to #0a0f24)
	vec3 void_deep = vec3(0.008, 0.011, 0.032);
	vec3 void_indigo = vec3(0.022, 0.032, 0.086);
	vec3 neb_teal = vec3(0.016, 0.125, 0.165);
	vec3 neb_violet = vec3(0.085, 0.036, 0.195);
	vec3 dust_amber = vec3(0.195, 0.132, 0.080);

	float n1 = fbm(p * 0.0014 + vec2(TIME * 0.004, -TIME * 0.003));
	float n2 = fbm(p * 0.0028 - vec2(n1 * 0.85, TIME * 0.005));
	float n3 = fbm(p * 0.0044 + vec2(2.3, -1.7));

	vec3 bg = mix(void_deep, void_indigo, smoothstep(0.28, 0.78, n1));
	bg += neb_teal * smoothstep(0.42, 0.85, n2) * 0.45;
	bg += neb_violet * pow(smoothstep(0.36, 0.82, n1 * 0.6 + n3 * 0.4), 1.6) * 0.48;

	// Soft dusty-amber nebula cloud on lower-right behind gravitational anomalies
	vec2 dust_center = focus + vec2(175.0, 155.0);
	float dust_dist = length(world_p - dust_center);
	float dust_cloud = exp(-dust_dist * dust_dist / (240.0 * 240.0)) * smoothstep(0.28, 0.76, n3);
	bg += dust_amber * dust_cloud * 1.05;

	// 2. Soft blurred spore bokeh (no hollow geometric rings)
	vec3 t_far, t_mid, t_near, t_bokeh;
	float s_far = star_layer(world_p - focus * 0.14, 68.0, 0.55, 0.016, 0.038, 0.0, t_far);
	float s_mid = star_layer(world_p - focus * 0.36 + vec2(27.3, -14.8), 135.0, 0.72, 0.020, 0.052, 0.18, t_mid);
	float s_near = star_layer(world_p - focus * 0.68 + vec2(-63.1, 39.4), 240.0, 0.82, 0.024, 0.068, 0.40, t_near);
	float b_spore = bokeh_spore_layer(world_p - focus * 0.52 + vec2(14.0, -32.0), 195.0, 0.74, t_bokeh);

	bg += t_far * (s_far * 0.55);
	bg += t_mid * (s_mid * 0.88);
	bg += t_near * (s_near * 1.15);
	bg += t_bokeh * (b_spore * 0.36);

	float dist_focus = length(world_p - focus);
	bg *= 1.0 - smoothstep(320.0, 1150.0, dist_focus) * 0.55;

	ALBEDO = bg * layer_alpha;
	ALPHA = clamp(layer_alpha, 0.0, 1.0);
}
