shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	float fade = clamp(layer_alpha, 0.0, 1.0);

	// Subtle abyssal lens ripple
	float wave1 = sin(SCREEN_UV.y * 8.0 + TIME * 1.1) * 0.0006;
	float wave2 = cos(SCREEN_UV.x * 7.0 - TIME * 0.9) * 0.0005;
	vec2 warped_uv = clamp(SCREEN_UV + vec2(wave1, wave2) * fade, vec2(0.001), vec2(0.999));
	vec3 scene_col = textureLod(screen_tex, warped_uv, 0.0).rgb;

	// Deep abyssal-indigo corner vignette for high contrast against neon shaders
	vec2 centered = (SCREEN_UV - vec2(0.5)) * 2.0;
	float radial = length(centered);
	float vig = smoothstep(0.58, 1.32, radial);
	vec3 abyssal_void = vec3(0.008, 0.012, 0.032);
	vec3 final_col = mix(scene_col, abyssal_void, vig * 0.62);

	COLOR = vec4(final_col, smoothstep(0.01, 0.08, fade) * 0.75);
}
