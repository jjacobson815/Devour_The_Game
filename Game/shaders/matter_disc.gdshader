shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

// Per-instance billboarded celestial spheres for the MultiMesh. Instance color carries the tint; shaded with 3D radial falloff.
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
	float a = smoothstep(1.0, 0.82, d);
	// Subtle 3D sphere highlight toward upper-left so matter reads as volumetric in isometric view.
	float spec = smoothstep(0.85, 0.0, length(c - vec2(-0.22, -0.22)));
	ALBEDO = COLOR.rgb * (0.95 + 0.85 * spec);
	ALPHA = a * COLOR.a;
}
