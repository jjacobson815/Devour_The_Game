shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform float strength : hint_range(0.0, 0.5) = 0.20;
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.0833;
uniform float chromatic : hint_range(0.0, 0.03) = 0.010;
uniform float swirl_strength : hint_range(0.0, 0.8) = 0.34;
uniform vec3 ring_tint : source_color = vec3(1.0, 0.86, 0.52);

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

	if (d >= 0.98) {
		ALBEDO = vec3(0.0);
		ALPHA = 0.0;
	} else if (r_uv < horizon_radius) {
		ALBEDO = vec3(0.0);
		ALPHA = 1.0;
	} else {
		float edge_fade = smoothstep(0.95, 0.25, d);
		vec2 dir = delta_uv / max(r_uv, 1e-4);
		vec2 tang = vec2(-dir.y, dir.x);
		float shadow_edge = 1.0 - smoothstep(horizon_radius, horizon_radius + 0.004, r_uv);
		float dist_out = r_uv - horizon_radius;
		float dist_norm = max(dist_out / max(0.5 - horizon_radius, 1e-3), 0.0);

		float falloff = clamp(1.0 - d, 0.0, 1.0);
		float lens_profile = exp(-dist_norm * 4.4) * falloff;
		float radial_pull = (strength * 2.3) * lens_profile + (strength * 0.62) * falloff * falloff / max(dist_norm * 2.2 + 0.22, 0.22);
		float inner_swirl = swirl_strength * exp(-dist_norm * 5.0) * falloff;
		float swirl_wave = inner_swirl * (0.78 + 0.22 * sin(atan(delta_uv.y, delta_uv.x) * 4.0 - TIME * 1.15));

		vec2 bend_uv = (dir * min(radial_pull, 0.45) - tang * swirl_wave * 0.34) * v_screen_scale;
		vec2 sample_uv = clamp(SCREEN_UV - bend_uv, vec2(0.002), vec2(0.998));

		vec2 chrom_uv = dir * (chromatic * 14.0 * falloff * (0.35 + 0.65 * exp(-dist_norm * 3.8))) * v_screen_scale;
		vec3 col;
		col.r = textureLod(screen_tex, clamp(sample_uv + chrom_uv, vec2(0.002), vec2(0.998)), 0.0).r;
		col.g = textureLod(screen_tex, sample_uv, 0.0).g;
		col.b = textureLod(screen_tex, clamp(sample_uv - chrom_uv, vec2(0.002), vec2(0.998)), 0.0).b;

		float photon_ring = exp(-pow((r_uv - (horizon_radius + 0.003)) * 200.0, 2.0)) * 0.92;
		float einstein_halo = exp(-pow((r_uv - (horizon_radius + 0.018)) * 62.0, 2.0)) * 0.24;
		vec3 ring_col = mix(ring_tint, vec3(1.6, 1.45, 1.05), 0.55) * photon_ring + ring_tint * einstein_halo;

		vec3 final_col = mix(col, vec3(0.0), shadow_edge) + ring_col * (1.0 - shadow_edge);
		float alpha = max(shadow_edge, max(clamp(photon_ring + einstein_halo * 0.8, 0.0, 1.0), edge_fade * 0.95));
		ALBEDO = final_col * (1.0 - shadow_edge);
		ALPHA = clamp(alpha, 0.0, 1.0);
	}
}
