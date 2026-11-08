shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

// Screen-space gravitational lensing. Billboarded so the event horizon and Einstein ring remain spherical in isometric view.
uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
uniform float strength : hint_range(0.0, 0.5) = 0.12;
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.0833; // fraction of quad half-extent
uniform float chromatic : hint_range(0.0, 0.02) = 0.004;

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
	vec2 c = (UV - vec2(0.5)) * 2.0;
	float d = length(c);
	float falloff = clamp(1.0 - d, 0.0, 1.0);
	vec2 dir = c / max(d, 1e-4);
	// Einstein-ring style deflection: strongest near the horizon, vanishing at the quad edge.
	float bend = strength * falloff * falloff / max(d, horizon_radius);
	vec2 uv = SCREEN_UV - dir * bend;
	vec3 col;
	col.r = textureLod(screen_tex, uv + dir * chromatic, 0.0).r;
	col.g = textureLod(screen_tex, uv, 0.0).g;
	col.b = textureLod(screen_tex, uv - dir * chromatic, 0.0).b;
	// Spherical 3D event horizon shadow + Einstein lensing ring around the core.
	float horizon_mask = 1.0 - smoothstep(horizon_radius * 0.95, horizon_radius * 1.35, d);
	float einstein_ring = exp(-pow((d - horizon_radius * 1.45) * 18.0, 2.0)) * 0.45;
	float lensed_luma = max(col.r, max(col.g, col.b));
	float lens_alpha = clamp(lensed_luma * smoothstep(1.0, 0.35, d), 0.0, 0.85);
	ALBEDO = col * (1.0 - horizon_mask) + vec3(0.55, 0.75, 1.0) * einstein_ring;
	ALPHA = clamp(horizon_mask + einstein_ring + lens_alpha, 0.0, 1.0);
}
