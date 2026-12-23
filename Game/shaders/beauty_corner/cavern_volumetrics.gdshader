shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform bool is_god_ray = false;
uniform vec3 mist_color_deep : source_color = vec3(0.06, 0.19, 0.32);
uniform vec3 mist_color_glow : source_color = vec3(0.18, 0.54, 0.68);
uniform vec3 ray_color : source_color = vec3(0.42, 0.88, 0.96);
uniform float density : hint_range(0.0, 1.0) = 0.42;
uniform float time_offset = 0.0;
uniform float clay_mode = 0.0;
uniform vec2 mist_uv_scale = vec2(1.0);

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise2d(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * noise2d(p);
		p = p * 2.07 + vec2(7.3, 13.1);
		a *= 0.5;
	}
	return v;
}

void fragment() {
	float t = TIME + time_offset;
	if (is_god_ray) {
		float edge_x = abs(UV.x - 0.5) * 2.0;
		float radial = pow(clamp(1.0 - edge_x, 0.0, 1.0), 2.8) * smoothstep(1.0, 0.72, edge_x);
		float fade_top = smoothstep(0.0, 0.28, UV.y);
		float fade_bot = smoothstep(1.0, 0.38, UV.y);

		float s1 = 0.5 + 0.5 * sin(UV.x * 16.0 + UV.y * 2.4 - t * 0.45);
		float s2 = 0.5 + 0.5 * sin(UV.x * 27.0 - UV.y * 3.1 + t * 0.30);
		float n = fbm(vec2(UV.x * 4.5, UV.y * 1.8 - t * 0.08));
		float shimmer = (0.58 + 0.42 * (s1 * 0.55 + s2 * 0.45)) * (0.65 + 0.55 * n);

		float beam = radial * fade_top * fade_bot * shimmer * density * (1.0 - clay_mode * 0.65);
		vec3 col = mix(ray_color, vec3(0.76), clay_mode);
		ALBEDO = col * (1.35 * beam);
		ALPHA = clamp(beam, 0.0, 0.60);
	} else {
		vec2 centered = UV - vec2(0.5);
		float radial_fade = smoothstep(0.65, 0.12, length(centered * vec2(0.85, 1.05)));
		vec2 flow_uv = UV * vec2(3.6, 2.4) * mist_uv_scale + vec2(t * 0.03, -t * 0.018);
		float f1 = fbm(flow_uv);
		float f2 = fbm(flow_uv * 1.9 - vec2(t * 0.025, t * 0.012));
		float mist = clamp(f1 * 0.62 + f2 * 0.48, 0.0, 1.0);

		vec3 mist_col = mix(mist_color_deep, mist_color_glow, smoothstep(0.25, 0.85, mist));
		mist_col = mix(mist_col, vec3(dot(mist_col, vec3(0.299, 0.587, 0.114)) * 1.45), clay_mode);
		ALBEDO = mist_col;
		ALPHA = clamp(radial_fade * (0.28 + 0.72 * mist) * density, 0.0, 0.85);
	}
}
