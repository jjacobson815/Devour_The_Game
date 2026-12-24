shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Campaign Area 2 ground, terraces and coral walls. It repeats the structure of Area 1's tissue deck (broad folds, cell
// seams, porous iridescent walls) at the same world scale, recoloured for deep water, so both areas read as one game.
uniform bool is_wall = false;
uniform vec3 silt_dark : source_color = vec3(0.075, 0.135, 0.180);
uniform vec3 silt_light : source_color = vec3(0.150, 0.265, 0.320);
uniform vec3 seam_glow : source_color = vec3(0.060, 0.420, 0.520);
uniform vec3 vortex_pos = vec3(0.0);

varying vec3 v_pos;
varying vec3 v_nrm;

vec2 hash22(vec2 p) {
	p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
	return fract(sin(p) * 43758.5453);
}

// x: distance to the nearest cell centre, y: distance to the seam, z: cell id
vec3 cells(vec2 x) {
	vec2 n = floor(x), f = fract(x);
	float d1 = 8.0, d2 = 8.0, id = 0.0;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 g = vec2(float(i), float(j));
			vec2 o = hash22(n + g);
			vec2 r = g + 0.15 + 0.70 * o - f;
			float d = dot(r, r);
			if (d < d1) { d2 = d1; d1 = d; id = o.x; } else if (d < d2) { d2 = d; }
		}
	}
	return vec3(sqrt(d1), sqrt(d2) - sqrt(d1), id);
}

vec3 coral_film(float phase) {
	return vec3(0.36, 0.30, 0.46) + vec3(0.34, 0.27, 0.30) * cos(6.28318 * (vec3(1.0, 0.9, 0.8) * phase + vec3(0.02, 0.38, 0.62)));
}

void vertex() {
	v_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	// Rock between the camera and the player dissolves, so the player is never lost behind a wall.
	vec3 pv = (VIEW_MATRIX * vec4(vortex_pos, 1.0)).xyz;
	float in_front = smoothstep(0.1, 0.8, VERTEX.z - pv.z) * smoothstep(0.15, 0.5, v_pos.y - vortex_pos.y);
	float off_axis = length(VERTEX.xy / VERTEX.z * pv.z - pv.xy);
	float hide = in_front * smoothstep(3.6, 1.7, off_axis) * 0.86;
	if (hide > fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))))) discard;

	vec3 n = normalize(v_nrm);
	if (dot(NORMAL, VIEW) < 0.0) { NORMAL = -NORMAL; n = -n; }
	float side = 1.0 - smoothstep(0.45, 0.85, abs(n.y));
	// Side faces are mapped along their own height so the pattern does not smear.
	vec2 p = mix(v_pos.xz, vec2(v_pos.x + v_pos.z, v_pos.y * 1.6), side);
	float fresnel = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 2.0);
	float near = exp(-length(v_pos.xz - vortex_pos.xz) * 0.16);

	vec2 warp = vec2(sin(p.y * 0.23 + sin(p.x * 0.13)), sin(p.x * 0.19 - sin(p.y * 0.16))) * 2.0;
	vec2 q = p + warp;

	if (is_wall || side > 0.5) {
		// Rounded pits of three sizes with wet, iridescent rims between them, like the porous walls of Area 1.
		float big = cells(q * 0.55).x, mid = cells(q * 1.25 + 7.3).x, small = cells(q * 2.9 + 3.1).x;
		float pit = max(max(smoothstep(0.42, 0.16, big) * 0.95, smoothstep(0.36, 0.14, mid) * 0.8), smoothstep(0.34, 0.12, small) * 0.45);
		float rim = clamp(smoothstep(0.30, 0.44, big) * smoothstep(0.62, 0.46, big) + smoothstep(0.26, 0.36, mid) * smoothstep(0.52, 0.38, mid) * 0.6, 0.0, 1.0);
		float drift = sin(q.x * 0.31 + sin(q.y * 0.27) * 1.7) + sin(q.y * 0.37 - q.x * 0.11);
		vec3 film = coral_film(drift * 0.22 + fresnel * 0.6 + rim * 0.25);
		float shade = 1.0 - 0.88 * pit;
		vec3 col = mix(silt_dark * 0.9, film, is_wall ? 0.30 + 0.55 * rim : 0.12 + 0.25 * rim);
		ALBEDO = mix(vec3(dot(col, vec3(0.33))), col, 0.72) * shade * 0.50;
		ROUGHNESS = mix(0.55, 0.16, rim);
		SPECULAR = 0.55;
		EMISSION = film * (0.015 + 0.055 * rim) * shade + vec3(0.9, 0.55, 0.28) * near * 0.05;
	} else {
		float fold = mix(0.5 + 0.5 * sin(q.x * 0.63 + q.y * 0.18), 0.5 + 0.5 * sin(q.y * 0.46 - q.x * 0.21), 0.42);
		vec3 c = cells(q * 0.16);
		vec3 grit = cells(p * 1.15);
		float seam = 1.0 - smoothstep(0.03, 0.15, c.y);
		float shoulder = smoothstep(0.04, 0.12, c.y) * (1.0 - smoothstep(0.14, 0.28, c.y));
		float light = 0.58 + 0.55 * fold + 0.16 * c.z - 0.38 * seam + 0.12 * shoulder - 0.10 * smoothstep(0.32, 0.05, grit.x);
		// Terraces are paler, so height reads without a grid.
		vec3 col = mix(silt_dark, silt_light, clamp(fold * 0.45 + COLOR.r * 0.55, 0.0, 1.0)) * light;
		col *= mix(0.62, 1.0, clamp(COLOR.a, 0.0, 1.0));
		float caustic = pow(1.0 - clamp(cells(p * 0.42 + vec2(TIME * 0.10, sin(TIME * 0.21) * 0.4)).y * 2.2, 0.0, 1.0), 5.0);
		ALBEDO = col;
		ROUGHNESS = 0.82;
		SPECULAR = 0.12;
		EMISSION = col * 0.16 + seam_glow * (caustic * 0.050 + seam * 0.018) + silt_light * COLOR.g * 0.10 + vec3(0.9, 0.62, 0.36) * near * 0.022;
	}
}
