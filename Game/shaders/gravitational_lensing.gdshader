shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// Screen-space gravitational & biological micro-siphon lensing.
// Billboarded so the event horizon and Einstein ring remain circular in isometric view.
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform float strength : hint_range(0.0, 0.5) = 0.16;
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.0833;
uniform float chromatic : hint_range(0.0, 0.03) = 0.008;
uniform vec3 ring_tint : source_color = vec3(0.45, 0.98, 0.92);
uniform float tier_index = 1.0;
uniform float boss_mode = 0.0;
uniform float swirl_strength : hint_range(0.0, 0.8) = 0.28;

varying vec2 v_screen_scale;

void vertex() {
	float sx = length(MODEL_MATRIX[0].xyz);
	float sz = length(MODEL_MATRIX[2].xyz);
	mat4 mv = VIEW_MATRIX * mat4(
		vec4(normalize(INV_VIEW_MATRIX[0].xyz) * sx, 0.0),
		vec4(normalize(INV_VIEW_MATRIX[2].xyz), 0.0),
		vec4(-normalize(INV_VIEW_MATRIX[1].xyz) * sz, 0.0),
		MODEL_MATRIX[3]
	);
	MODELVIEW_MATRIX = mv;

	vec4 clip_c = PROJECTION_MATRIX * (mv * vec4(0.0, 0.0, 0.0, 1.0));
	vec4 clip_r = PROJECTION_MATRIX * (mv * vec4(0.5, 0.0, 0.0, 1.0));
	vec4 clip_u = PROJECTION_MATRIX * (mv * vec4(0.0, 0.0, -0.5, 1.0));
	vec2 ndc_c = clip_c.xy / max(abs(clip_c.w), 1e-4);
	vec2 ndc_r = clip_r.xy / max(abs(clip_r.w), 1e-4);
	vec2 ndc_u = clip_u.xy / max(abs(clip_u.w), 1e-4);
	v_screen_scale = clamp(vec2(length(ndc_r - ndc_c), length(ndc_u - ndc_c)) * 0.5, vec2(0.005), vec2(0.45));
}

void fragment() {
	vec2 delta_uv = UV - vec2(0.5);
	float r_uv = length(delta_uv);
	float d = r_uv * 2.0;

	if (d >= 1.0) {
		ALBEDO = vec3(0.0);
		ALPHA = 0.0;
	} else if (boss_mode > 0.5) {
		// Soft translucent membrane fluid refraction behind the Mitotic Leviathan super-cell
		float env = smoothstep(0.86, 0.22, d);
		vec2 dir = delta_uv / max(r_uv, 1e-4);
		float wave = 0.5 + 0.5 * sin(atan(delta_uv.y, delta_uv.x) * 6.0 + TIME * 0.75);
		vec2 bend_uv = dir * (0.18 * env * (0.7 + 0.3 * wave)) * v_screen_scale;
		vec2 sample_uv = clamp(SCREEN_UV - bend_uv, vec2(0.002), vec2(0.998));
		vec3 bg_col = textureLod(screen_tex, sample_uv, 0.0).rgb;
		vec3 cytoplasm_tint = vec3(0.014, 0.068, 0.058);
		vec3 final_col = mix(bg_col, cytoplasm_tint, env * 0.25);
		ALBEDO = final_col;
		ALPHA = clamp(env * 0.78, 0.0, 0.85);
	} else if (r_uv < horizon_radius) {
		// Pitch-black micro-singularity / Schwarzschild event horizon shadow
		ALBEDO = vec3(0.0);
		ALPHA = 1.0;
	} else {
		float edge_fade = smoothstep(1.0, 0.36, d);
		vec2 dir = delta_uv / max(r_uv, 1e-4);
		vec2 tang = vec2(-dir.y, dir.x);
		float shadow_edge = 1.0 - smoothstep(horizon_radius, horizon_radius + 0.004, r_uv);
		float dist_out = r_uv - horizon_radius;
		float dist_norm = max(dist_out / max(0.5 - horizon_radius, 1e-3), 0.0);

		// Radial Einstein refraction + Tier 1 biological siphon inner-edge swirl (scaled to quad screen footprint)
		float falloff = clamp(1.0 - d, 0.0, 1.0);
		float lens_profile = exp(-dist_norm * 5.2) * falloff * falloff;
		float radial_pull = (strength * 2.4) * lens_profile + (strength * 0.65) * falloff * falloff / max(dist_norm * 2.5 + 0.22, 0.22);
		float is_bio = 1.0 - smoothstep(1.25, 2.0, tier_index);
		float inner_swirl = is_bio * swirl_strength * exp(-dist_norm * 6.5) * falloff;
		float siphon_twist = inner_swirl * (0.75 + 0.25 * sin(atan(delta_uv.y, delta_uv.x) * 4.0 - TIME * 0.85));
		vec2 offset_uv = (dir * min(radial_pull, 0.45) - tang * siphon_twist * 0.28) * v_screen_scale;
		vec2 sample_uv = clamp(SCREEN_UV - offset_uv, vec2(0.002), vec2(0.998));

		vec2 chrom_uv = dir * (chromatic * 14.0 * falloff * (0.35 + 0.65 * exp(-dist_norm * 4.0))) * v_screen_scale;
		vec3 col;
		col.r = textureLod(screen_tex, clamp(sample_uv + chrom_uv, vec2(0.002), vec2(0.998)), 0.0).r;
		col.g = textureLod(screen_tex, sample_uv, 0.0).g;
		col.b = textureLod(screen_tex, clamp(sample_uv - chrom_uv, vec2(0.002), vec2(0.998)), 0.0).b;

		// Crisp photon / Einstein rim hugging the outer edge of the event horizon
		float photon_ring = exp(-pow((r_uv - (horizon_radius + 0.0025)) * 210.0, 2.0)) * 0.72;
		float einstein_halo = exp(-pow((r_uv - (horizon_radius + 0.016)) * 65.0, 2.0)) * 0.16;
		vec3 ring_col = mix(ring_tint, vec3(1.15, 1.18, 1.22), 0.45) * photon_ring + ring_tint * einstein_halo;

		float warp_zone = smoothstep(0.98, 0.14, d);
		vec3 final_col = mix(col, vec3(0.0), shadow_edge) + ring_col * (1.0 - shadow_edge);
		float alpha = max(shadow_edge, max(clamp(photon_ring + einstein_halo * 0.8, 0.0, 1.0), warp_zone * 0.96 * edge_fade));
		ALBEDO = final_col * (1.0 - shadow_edge);
		ALPHA = clamp(alpha, 0.0, 1.0);
	}
}
