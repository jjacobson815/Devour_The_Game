shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, shadows_disabled, fog_disabled;

uniform sampler2D sprite_sheet : source_color, filter_linear_mipmap, repeat_disable;
uniform float cols = 4.0;
uniform float rows = 2.0;
uniform float anim_fps = 10.0;
uniform float spin_speed = 0.0;
uniform float seed = 0.0;
uniform float edible_mix : hint_range(0.0, 1.0) = 0.0;
uniform float hit_flash : hint_range(0.0, 1.0) = 0.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform vec2 pull_dir = vec2(1.0, 0.0);
uniform float pull_strength : hint_range(0.0, 1.5) = 0.0;
uniform vec3 rim_tint : source_color = vec3(0.45, 0.96, 1.0);

void vertex() {
	// Subtle organic breathing + gravitational stretch toward the active singularity
	float breath = 1.0 + 0.035 * sin(TIME * 3.4 + seed * 6.28318);
	vec2 xz = VERTEX.xz * breath;

	float pull = clamp(pull_strength, 0.0, 1.5);
	if (pull > 0.001) {
		vec2 pdir = normalize(pull_dir + vec2(1e-5, 0.0));
		float along = dot(xz, pdir);
		vec2 perp = xz - pdir * along;
		// Stretch along gravitational pull vector and compress slightly perpendicular
		xz = pdir * (along * (1.0 + pull * 0.42)) + perp * (1.0 - pull * 0.14);
	}
	VERTEX.xz = xz;
}

void fragment() {
	float total_frames = max(1.0, cols * rows);
	float eff_fps = anim_fps + clamp(spin_speed * 0.35, 0.0, 8.0) + pull_strength * 4.5;
	float frame_idx = floor(mod(TIME * eff_fps + seed * total_frames, total_frames));
	float col = mod(frame_idx, cols);
	float row = floor(frame_idx / cols);

	// Slight inset inside cell to prevent bleeding across mip levels
	vec2 cell_uv = clamp(UV, vec2(0.004), vec2(0.996));
	vec2 sheet_uv = (vec2(col, row) + cell_uv) / vec2(cols, rows);
	vec4 tex = texture(sprite_sheet, sheet_uv);

	float alpha = tex.a * clamp(layer_alpha, 0.0, 1.0);
	if (alpha < 0.04) {
		discard;
	}

	vec3 col_rgb = tex.rgb;

	// Subtle iridescent vibrancy boost + edible pulse telegraph
	float pulse = 0.5 + 0.5 * sin(TIME * 4.2 + seed * 6.28318);
	vec2 centered = (UV - vec2(0.5)) * 2.0;
	float edge_ring = smoothstep(0.45, 0.92, length(centered));

	// Edible organisms get a crisp cyan-gold outer shimmer so consumption readability stays instant
	vec3 edible_glow = mix(vec3(0.24, 0.98, 0.92), vec3(1.0, 0.84, 0.36), pulse * 0.45);
	col_rgb += edible_glow * edge_ring * edible_mix * 0.32;

	// Gravitational strain glow when being actively pulled into the vortex
	col_rgb += vec3(1.0, 0.78, 0.42) * clamp(pull_strength, 0.0, 1.0) * (0.18 + 0.25 * edge_ring);

	// Crisp white-gold hit flash on armor strip / crit
	col_rgb = mix(col_rgb, vec3(1.15, 0.96, 0.72), clamp(hit_flash, 0.0, 1.0));

	ALBEDO = col_rgb * 1.12;
	ALPHA = alpha;
}
