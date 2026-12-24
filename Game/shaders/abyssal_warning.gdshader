shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never, depth_test_disabled, blend_mix;

// Flat ground markers for everything in campaign Area 2 that can hurt or shove the player.
// INSTANCE_CUSTOM: x = kind, y = strength 0..1, z = charge 0..1, w = unused. Local +X is the direction of a current.
varying flat vec4 v_c;

void vertex() { v_c = INSTANCE_CUSTOM; }

float band(float d, float at, float w) { return smoothstep(w, 0.0, abs(d - at)); }

void fragment() {
	vec2 p = (UV - 0.5) * 2.0;
	float d = length(p);
	float a = atan(p.y, p.x);
	int kind = int(v_c.x + 0.5);
	float inside = smoothstep(1.0, 0.97, d);
	vec3 col = vec3(1.0);
	float al = 0.0;

	if (kind == 0) {
		// Vent current: chevrons travel the way it pushes.
		col = vec3(1.0, 0.46, 0.14);
		float chev = fract(p.x * 2.6 - abs(p.y) * 1.5 - TIME * (0.5 + 0.9 * v_c.y));
		al = smoothstep(0.62, 0.80, chev) * smoothstep(1.0, 0.86, chev) * smoothstep(1.0, 0.45, d) * 0.42 * (0.4 + 0.6 * v_c.y);
		al += band(d, 0.96, 0.022) * 0.55 + (1.0 - d) * 0.07;
	} else if (kind == 1) {
		// Eddy: spiral arms show the way it turns.
		col = vec3(0.46, 0.62, 1.0);
		float arm = 0.5 + 0.5 * sin(a * 3.0 - d * 9.0 - TIME * 2.4);
		al = smoothstep(0.72, 0.96, arm) * smoothstep(1.0, 0.7, d) * smoothstep(0.05, 0.3, d) * 0.30 + band(d, 0.96, 0.02) * 0.45;
	} else if (kind == 2) {
		// Crushing pressure: a ring closes on the centre and bites when it gets there.
		col = vec3(1.0, 0.22, 0.26);
		al = band(d, 1.0 - v_c.z, 0.035) * (0.25 + 0.65 * v_c.z) + band(d, 0.97, 0.02) * 0.6 + 0.05 + 0.10 * v_c.z * v_c.z;
	} else if (kind == 3) {
		// Siphonophore: broken red ring at stinging distance.
		col = vec3(1.0, 0.20, 0.34);
		al = band(d, 0.93, 0.055) * smoothstep(-0.15, 0.15, sin(a * 7.0 + TIME * 1.6)) * (0.35 + 0.65 * v_c.y);
	} else if (kind == 4) {
		// Behemoth pulse charging: the disc fills from the boss to the real edge of the shove.
		col = mix(vec3(1.0, 0.55, 0.25), vec3(1.0, 0.22, 0.42), v_c.z);
		al = band(d, 0.985, 0.014) * (0.35 + 0.65 * v_c.z) + smoothstep(v_c.z, v_c.z - 0.05, d) * 0.13 + band(d, v_c.z * 0.97, 0.03) * 0.55;
	} else if (kind == 5) {
		// Behemoth pulse released.
		col = vec3(1.0, 0.62, 0.70);
		al = band(d, v_c.z, 0.10) * (1.0 - v_c.z) * 0.95;
	} else {
		// Drone pull: amber hatching while it charges, cyan streaks rushing in while it drags.
		float pulling = step(0.5, v_c.y);
		col = mix(vec3(1.0, 0.70, 0.20), vec3(0.25, 0.92, 1.0), pulling);
		float dash = step(0.0, sin(a * 24.0 + TIME * 1.5));
		float warn = band(d, 0.985, 0.018) * dash * (0.35 + 0.65 * v_c.z) + band(d, 1.0 - v_c.z * 0.9, 0.012) * 0.30;
		float lane = (a / 6.28318 + 0.5) * 44.0;
		float seed = fract(sin(floor(lane) * 91.7) * 4373.1);
		float ray = smoothstep(0.5, 0.0, abs(fract(lane) - 0.5) * (1.6 + seed));
		float run = fract(d * 1.3 + TIME * (1.1 + 0.7 * seed) + seed * 7.0);
		float drag = ray * smoothstep(0.35, 0.85, run) * smoothstep(1.0, 0.88, run) * smoothstep(0.10, 0.4, d) * smoothstep(1.0, 0.8, d) * 0.32 + band(d, 0.985, 0.016) * 0.85 + 0.012;
		al = mix(warn, drag, pulling);
	}
	ALBEDO = col * 0.85;
	ALPHA = clamp(al * inside, 0.0, 0.9);
}
