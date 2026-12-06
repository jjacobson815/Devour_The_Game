shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec4 u_cyan_tint : source_color = vec4(0.14, 0.84, 1.00, 1.0);
uniform vec4 u_violet_tint : source_color = vec4(0.76, 0.24, 0.98, 1.0);
uniform vec4 u_core_white : source_color = vec4(0.82, 0.96, 1.00, 1.0);
uniform float u_glow_strength : hint_range(0.0, 8.0) = 0.92;

varying vec3 v_local_pos;
varying vec3 v_local_nrm;
varying vec4 v_custom;

void vertex() {
	v_local_pos = VERTEX;
	v_local_nrm = NORMAL;
	v_custom = INSTANCE_CUSTOM;
}

void fragment() {
	vec3 nrm = normalize(NORMAL);
	vec3 view_dir = normalize(VIEW);

	float ndotv = clamp(dot(nrm, view_dir), 0.0, 1.0);
	float fresnel = pow(1.0 - ndotv, 2.4);

	// Facet orientation + view angle drives sharp iridescent crystal dispersion
	float phase = dot(nrm, vec3(0.57, 0.43, 0.70)) * 3.8
		+ dot(v_local_pos, vec3(2.1, 1.7, 2.5))
		+ ndotv * 3.2
		+ v_custom.x * 6.28318;

	float band_a = 0.5 + 0.5 * sin(phase);
	float band_b = 0.5 + 0.5 * cos(phase * 1.4 + 1.1);

	vec3 irid = mix(u_cyan_tint.rgb, u_violet_tint.rgb, band_a);
	irid = mix(irid, u_core_white.rgb, pow(band_b, 2.2) * 0.65);

	// Internal facet refraction core + crisp Fresnel edge glint
	float core_facet = pow(ndotv, 3.6);
	float tip_mask = smoothstep(0.20, 0.95, abs(v_local_pos.y));
	float twinkle = 0.84 + 0.16 * sin(TIME * 3.1 + v_custom.y * 12.566);

	vec3 refraction_glow = irid * (0.42 + 0.78 * core_facet + 0.65 * tip_mask);
	vec3 edge_glint = mix(u_cyan_tint.rgb, u_core_white.rgb, 0.40) * (fresnel * 1.45);

	ALBEDO = mix(irid * 0.48, u_core_white.rgb, core_facet * 0.32);
	ROUGHNESS = 0.06;
	METALLIC = 0.35;
	SPECULAR = 1.0;
	CLEARCOAT = 0.90;
	CLEARCOAT_ROUGHNESS = 0.04;
	EMISSION = (refraction_glow + edge_glint) * u_glow_strength * twinkle;
}
