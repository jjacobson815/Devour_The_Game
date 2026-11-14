shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_add, shadows_disabled;

uniform vec3 core_color : source_color = vec3(1.0, 0.98, 1.0);
uniform vec3 edge_color : source_color = vec3(0.28, 0.72, 1.0);
uniform float intensity = 3.2;

void fragment() {
	// UV.x runs 0..1 from singularity origin to lance tip; UV.y runs 0..1 across beam width.
	float cross_d = abs(UV.y - 0.5) * 2.0;
	float along = UV.x;
	// Erupt cleanly from outside the photon sphere (avoid blooming across the black hole shadow core)
	float envelope = smoothstep(0.05, 0.13, along) * smoothstep(1.0, 0.72, along);
	float spine = exp(-cross_d * cross_d * 10.0);
	float sheath = smoothstep(1.0, 0.15, cross_d);
	float knot = 0.65 + 0.35 * sin(along * 46.0 - TIME * 18.0 + sin(UV.y * 8.0));
	float shock = 0.5 + 0.5 * sin(along * 18.0 - TIME * 28.0);
	vec3 col = mix(edge_color, core_color, clamp(spine * 1.15 + shock * 0.2, 0.0, 1.0));
	ALBEDO = col * (spine * 1.45 + sheath * 0.45 * knot) * envelope * intensity;
	ALPHA = clamp((spine + sheath * 0.55) * envelope, 0.0, 0.95);
}
