shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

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

void vertex() {
	float sx = length(MODEL_MATRIX[0].xyz);
	float sz = length(MODEL_MATRIX[2].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
		vec4(normalize(INV_VIEW_MATRIX[0].xyz) * sx, 0.0),
		vec4(normalize(INV_VIEW_MATRIX[2].xyz), 0.0),
		vec4(-normalize(INV_VIEW_MATRIX[1].xyz) * sz, 0.0),
		MODEL_MATRIX[3]
	);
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
		float wave = 0.5 + 0.5 * sin(atan(delta_uv.y, delta_uv.x) * 6.0 + TIME * 1.4);
		float bend = 0.018 * env * (0.7 + 0.3 * wave);
		vec2 sample_uv = clamp(SCREEN_UV - dir * bend, vec2(0.002), vec2(0.998));
		vec3 bg_col = textureLod(screen_tex, sample_uv, 0.0).rgb;
		vec3 cytoplasm_tint = vec3(0.014, 0.068, 0.058);
		vec3 final_col = mix(bg_col, cytoplasm_tint, env * 0.62);
		ALBEDO = final_col;
		ALPHA = clamp(env * 0.82, 0.0, 0.90);
	} else if (r_uv < horizon_radius) {
		// Pitch-black micro-singularity / Schwarzschild event horizon shadow
		ALBEDO = vec3(0.0);
		ALPHA = 1.0;
	} else {
		float edge_fade = smoothstep(1.0, 0.42, d);
		vec2 dir = delta_uv / max(r_uv, 1e-4);
		vec2 tang = vec2(-dir.y, dir.x);
		float shadow_edge = 1.0 - smoothstep(horizon_radius, horizon_radius + 0.004, r_uv);
		float dist_out = r_uv - horizon_radius;

		// Radial Einstein refraction + Tier 1 micro-scale biological siphon inner-edge swirl
		float falloff = clamp(1.0 - d, 0.0, 1.0);
		float bend = strength * falloff * falloff / max(dist_out * 2.0 + 0.055, 0.055);
		float is_bio = 1.0 - smoothstep(1.25, 2.0, tier_index);
		float inner_swirl = is_bio * swirl_strength * exp(-dist_out * 9.5) * falloff;
		float siphon_twist = inner_swirl * (0.75 + 0.25 * sin(atan(delta_uv.y, delta_uv.x) * 4.0 - TIME * 3.2));
		vec2 offset_uv = dir * bend - tang * siphon_twist * 0.22;
		vec2 sample_uv = clamp(SCREEN_UV - offset_uv, vec2(0.002), vec2(0.998));

		vec3 col;
		col.r = textureLod(screen_tex, clamp(sample_uv + dir * chromatic * falloff, vec2(0.002), vec2(0.998)), 0.0).r;
		col.g = textureLod(screen_tex, sample_uv, 0.0).g;
		col.b = textureLod(screen_tex, clamp(sample_uv - dir * chromatic * falloff, vec2(0.002), vec2(0.998)), 0.0).b;

		// Delicate tinted photon / siphon rim hugging the inner event horizon
		float photon_ring = exp(-pow((r_uv - (horizon_radius + 0.003)) * 165.0, 2.0)) * 0.58;
		float einstein_halo = exp(-pow((r_uv - (horizon_radius + 0.022)) * 45.0, 2.0)) * 0.16;
		vec3 ring_col = mix(ring_tint, vec3(1.12, 1.08, 1.02), 0.25) * photon_ring + ring_tint * einstein_halo;

		float warp_zone = smoothstep(0.98, 0.12, d);
		vec3 final_col = mix(col, vec3(0.0), shadow_edge) + ring_col * (1.0 - shadow_edge);
		float alpha = max(shadow_edge, max(clamp(photon_ring + einstein_halo * 0.85, 0.0, 1.0), warp_zone * 0.96 * edge_fade));
		ALBEDO = final_col * (1.0 - shadow_edge);
		ALPHA = clamp(alpha, 0.0, 1.0);
	}
}
