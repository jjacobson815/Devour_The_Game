shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	float fade = clamp(layer_alpha, 0.0, 1.0);

	// 1. Subtle underwater fluid lens distortion
	float wave1 = sin(SCREEN_UV.y * 10.0 + TIME * 1.4) * 0.0018;
	float wave2 = cos(SCREEN_UV.x * 8.0 - TIME * 1.1) * 0.0014;
	float wave3 = sin((SCREEN_UV.x + SCREEN_UV.y) * 6.0 + TIME * 0.75) * 0.0007;
	vec2 warp = vec2(wave1 + wave3, wave2 - wave3) * fade;
	vec2 warped_uv = clamp(SCREEN_UV + warp, vec2(0.001), vec2(0.999));

	vec3 scene_col = textureLod(screen_tex, warped_uv, 0.0).rgb;

	// 2. Diagonal underwater volumetric god-rays streaming from top-left toward bottom-right
	vec2 ray_dir = normalize(vec2(0.74, 0.67));
	vec2 ray_perp = vec2(-ray_dir.y, ray_dir.x);
	float proj_perp = dot(SCREEN_UV, ray_perp);
	float proj_along = dot(SCREEN_UV, ray_dir);

	float shaft_a = sin(proj_perp * 15.0 + TIME * 0.35 + sin(proj_perp * 5.0 - TIME * 0.2) * 0.8);
	float shaft_b = sin(proj_perp * 26.0 - TIME * 0.28 + 1.7);
	float shaft_c = cos(proj_perp * 9.0 + TIME * 0.18 + proj_along * 1.4);

	float raw_rays = smoothstep(0.05, 0.95, shaft_a * 0.5 + 0.5) * 0.55
	               + smoothstep(0.15, 0.98, shaft_b * 0.5 + 0.5) * 0.30
	               + smoothstep(0.20, 0.95, shaft_c * 0.5 + 0.5) * 0.25;

	float shimmer = 0.85 + 0.15 * sin(TIME * 1.1 + proj_along * 4.5 + proj_perp * 6.0);
	float depth_atten = (1.0 - smoothstep(0.02, 1.45, proj_along)) * 0.78 + 0.22;
	float ray_strength = clamp(raw_rays * shimmer * depth_atten, 0.0, 1.0);
	float ray_alpha = (0.04 + 0.10 * ray_strength) * fade;
	vec3 ray_color = vec3(0.24, 0.88, 0.92);

	vec3 lit_col = scene_col + ray_color * ray_alpha * (1.0 - scene_col * 0.35);

	// 3. Submerged optical vignette (outer 20% perimeter tinted with abyssal bioluminescent teal)
	vec2 centered = (SCREEN_UV - vec2(0.5)) * 2.0;
	float radial = length(centered);
	float box = max(abs(centered.x), abs(centered.y));
	float perim = mix(radial * 0.78, box, 0.35);
	float vig = smoothstep(0.68, 1.18, perim);

	vec3 abyssal_teal = vec3(0.01, 0.12, 0.18);
	float vig_amt = vig * 0.45 * fade;
	vec3 final_col = mix(lit_col, abyssal_teal, vig_amt);

	COLOR = vec4(final_col, smoothstep(0.01, 0.08, fade));
}
