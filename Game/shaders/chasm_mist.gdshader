shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec3 tier_color : source_color = vec3(0.1, 0.9, 0.7);
uniform vec3 mist_color : source_color = vec3(0.02, 0.09, 0.14);
uniform vec3 ray_color : source_color = vec3(0.16, 0.65, 0.72);
uniform float opacity : hint_range(0.0, 1.0) = 0.62;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.23);
	return fract(p.x * p.y);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float amp = 0.5;
	mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int k = 0; k < 4; k++) {
		v += amp * value_noise(p);
		p = rot * p * 2.02;
		amp *= 0.5;
	}
	return v;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = v_world_pos.xz;

	// Two drifting FBM mist layers
	float m1 = fbm(p * 0.0085 + vec2(TIME * 0.045, -TIME * 0.032));
	float m2 = fbm(p * 0.017 - vec2(TIME * 0.06, TIME * 0.04) + vec2(7.3, 19.1));
	float fog = clamp(m1 * 0.6 + m2 * 0.4, 0.0, 1.0);

	// Diagonal god-ray shafts drifting slowly through the chasm
	float shaft_coord = (p.x * 0.72 + p.y * 0.68) * 0.018 - TIME * 0.08;
	float shafts = pow(0.5 + 0.5 * sin(shaft_coord + m1 * 2.4), 3.0);
	float shaft_mod = smoothstep(0.32, 0.88, fbm(p * 0.005 + vec2(TIME * 0.02, 0.0)));
	float rays = shafts * shaft_mod;

	vec3 col = mix(mist_color, tier_color * 0.35 + mist_color, fog);
	col += ray_color * rays * 0.65;

	// Soft radial fade near outer world edges, letting receding background layer peek through
	float alpha = clamp((fog * 0.55 + rays * 0.35) * opacity, 0.08, 0.78);
	ALBEDO = col;
	ALPHA = alpha;
}
