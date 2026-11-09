shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

// Swirling accretion disk with a black event-horizon core. Quad UV 0..1 centered on the singularity.
uniform vec3 inner_color : source_color = vec3(1.0, 0.85, 0.5);
uniform vec3 outer_color : source_color = vec3(0.9, 0.2, 0.05);
uniform float horizon_radius : hint_range(0.0, 1.0) = 0.22;
uniform float spin_speed = 1.2;
uniform float arms = 5.0;
uniform float intensity = 1.6;
uniform float pull_ring_strength : hint_range(0.0, 1.0) = 0.35;

void fragment() {
	vec2 c = (UV - vec2(0.5)) * 2.0;
	float d = length(c);
	float ang = atan(c.y, c.x);
	// Differential rotation: inner material orbits faster (Keplerian-like).
	float swirl = ang + TIME * spin_speed / max(d, 0.15) + d * 6.0;
	float bands = 0.55 + 0.45 * sin(swirl * arms);
	float ring = smoothstep(horizon_radius, horizon_radius + 0.08, d) * smoothstep(1.0, 0.45, d);
	vec3 col = mix(inner_color, outer_color, clamp((d - horizon_radius) / (1.0 - horizon_radius), 0.0, 1.0));
	// Photon ring hugging the horizon.
	float photon = exp(-pow((d - horizon_radius * 1.15) * 28.0, 2.0));
	float pull_ring = exp(-pow((d - 0.95) * 42.0, 2.0)) * pull_ring_strength;
	ALBEDO = (col * bands * ring + inner_color * photon + outer_color * pull_ring) * intensity;
	ALPHA = 1.0;
}
