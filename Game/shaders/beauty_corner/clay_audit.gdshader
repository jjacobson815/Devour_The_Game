shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform float u_base_value : hint_range(0.05, 0.95) = 0.68;
uniform float u_ao_floor : hint_range(0.05, 0.6) = 0.16;
uniform float u_pore_scale : hint_range(0.5, 8.0) = 2.6;
uniform float u_pore_depth : hint_range(0.0, 1.0) = 0.55;
uniform float u_rim_boost : hint_range(0.0, 0.5) = 0.14;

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
				vec3 r = g + (0.15 + 0.70 * o) - f;
				float d = dot(r, r);
				md = min(md, d);
			}
		}
	}
	return sqrt(md);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 p = v_world_pos * u_pore_scale;
	float v0 = voronoi3d(p);
	float v1 = voronoi3d(p * 2.3 + vec3(4.2, 1.7, 9.1));
	float pore_mask = smoothstep(0.20, 0.58, v0) * 0.72 + smoothstep(0.18, 0.52, v1) * 0.28;

	// Finite-difference micro-pore relief perturbation in view space
	float eps = 0.04;
	float vx = voronoi3d(p + vec3(eps, 0.0, 0.0)) - v0;
	float vy = voronoi3d(p + vec3(0.0, eps, 0.0)) - v0;
	float vz = voronoi3d(p + vec3(0.0, 0.0, eps)) - v0;
	vec3 world_grad = vec3(vx, vy, vz) * (3.2 * u_pore_depth);
	vec3 view_grad = (VIEW_MATRIX * vec4(world_grad, 0.0)).xyz;
	NORMAL = normalize(NORMAL - view_grad);

	float vertex_ao = mix(u_ao_floor, 1.0, clamp(COLOR.r, 0.0, 1.0));
	float micro_ao = mix(1.0 - u_pore_depth * 0.65, 1.0, pore_mask);
	float combined_ao = clamp(vertex_ao * micro_ao, 0.05, 1.0);

	float ndotv = clamp(dot(NORMAL, normalize(VIEW)), 0.0, 1.0);
	float ridge_pop = clamp(COLOR.g, 0.0, 1.0) * 0.14;
	float rim = pow(1.0 - ndotv, 3.0) * u_rim_boost * combined_ao;

	float clay_val = u_base_value * combined_ao + ridge_pop * combined_ao + rim;
	ALBEDO = vec3(clay_val);
	ROUGHNESS = 0.82;
	METALLIC = 0.0;
	SPECULAR = 0.22;
	AO = combined_ao;
}
