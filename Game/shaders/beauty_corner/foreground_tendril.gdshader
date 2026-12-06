shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 u_tint : source_color = vec3(0.05, 0.04, 0.09);
uniform vec3 u_rim_tint : source_color = vec3(0.22, 0.34, 0.58);
uniform vec3 u_backlight_tint : source_color = vec3(0.85, 0.42, 0.16);
uniform float u_clay_mode = 0.0;
uniform float u_backlight_strength = 0.45;

varying vec3 v_world_pos;

vec3 hash33(vec3 p) {
	p = vec3(
		dot(p, vec3(127.1, 311.7, 74.7)),
		dot(p, vec3(269.5, 183.3, 246.1)),
		dot(p, vec3(113.5, 271.9, 124.6))
	);
	return fract(sin(p) * 43758.5453123);
}

float voronoi3d(vec3 x) {
	vec3 n = floor(x);
	vec3 f = fract(x);
	float md = 8.0;
	for (int k = -1; k <= 1; k++) {
		for (int j = -1; j <= 1; j++) {
			for (int i = -1; i <= 1; i++) {
				vec3 g = vec3(float(i), float(j), float(k));
				vec3 o = hash33(n + g);
				vec3 r = g + (0.18 + 0.64 * o) - f;
				md = min(md, dot(r, r));
			}
		}
	}
	return sqrt(md);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float v0 = voronoi3d(v_world_pos * 1.85);
	float pore = smoothstep(0.22, 0.60, v0);
	float ao = clamp(mix(0.12, 1.0, COLOR.r) * mix(0.45, 1.0, pore), 0.05, 1.0);

	float ndotv = clamp(dot(NORMAL, normalize(VIEW)), 0.0, 1.0);
	// Soft macro-lens out-of-focus edge falloff
	float fresnel = pow(1.0 - ndotv, 2.5);
	float thin_mask = clamp(COLOR.b, 0.0, 1.0);

	vec3 dark_col = u_tint * ao;
	vec3 clay_col = vec3(0.24) * ao + vec3(0.06) * fresnel;
	vec3 lit_col = mix(dark_col, clay_col, u_clay_mode);

	vec3 rim = u_rim_tint * (fresnel * 0.35 * ao) * (1.0 - u_clay_mode);
	vec3 warm_sss = u_backlight_tint * (thin_mask * u_backlight_strength * (0.35 + 0.65 * fresnel)) * (1.0 - u_clay_mode);

	ALBEDO = lit_col;
	ROUGHNESS = mix(0.68, 0.88, u_clay_mode);
	METALLIC = 0.04;
	SPECULAR = mix(0.35, 0.15, u_clay_mode);
	AO = ao;
	BACKLIGHT = u_backlight_tint * thin_mask * 0.7 * (1.0 - u_clay_mode);
	EMISSION = rim + warm_sss;
}
