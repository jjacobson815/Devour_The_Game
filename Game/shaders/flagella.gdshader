shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec4 base_color : source_color = vec4(0.35, 0.92, 1.0, 0.85);
uniform float swim_speed = 6.0;
uniform float wave_amp = 0.28;
uniform float seed = 0.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
	// UV.x = 0 at attachment point, UV.x = 1 at trailing tip
	float t = TIME * swim_speed + seed * 6.28318;
	float wave = sin(UV.x * 10.0 - t) * wave_amp * UV.x;
	float dist = abs((UV.y - 0.5) - wave);
	float thickness = mix(0.16, 0.02, UV.x);
	float line = smoothstep(thickness, thickness * 0.15, dist);
	float fade = (1.0 - UV.x * 0.85) * line;

	if (fade < 0.01) {
		discard;
	}

	ALBEDO = base_color.rgb * 1.25;
	ALPHA = clamp(fade * base_color.a * layer_alpha, 0.0, 1.0);
}
