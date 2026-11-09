shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

// Per-instance billboarded marine biological entities for Tier 2 MultiMesh.
// Decoded via instance COLOR.a:
// > 0.88: Schooling Krill
// > 0.72: Vent Pyrite Mineral Nugget
// > 0.58: Coral Barrier Node
// > 0.42: Armored Isopod
// > 0.26: Stinging Siphonophore
// <= 0.26: Abyssal Behemoth / Containment Drone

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

	if (COLOR.a > 0.88) {
		// Schooling Krill: streamlined oval body + swimming caudal tail beat
		float fin_wave = sin(c.x * 12.0 + TIME * 12.0) * 0.18;
		vec2 p = vec2(c.x * 0.75, (c.y + fin_wave) * 1.35);
		float kd = length(p);
		float a = smoothstep(1.0, 0.80, kd);
		float eye = smoothstep(0.18, 0.0, length(c - vec2(0.45, 0.12)));
		vec3 body_col = mix(COLOR.rgb * 0.9, vec3(0.9, 0.95, 1.0), eye * 0.8);
		float rim = smoothstep(0.45, 0.9, kd) * 0.6;
		ALBEDO = body_col + rim * COLOR.rgb;
		ALPHA = a * (0.75 + 0.25 * eye);
	} else if (COLOR.a > 0.72) {
		// Pyrite Mineral Nugget: faceted angular crystal SDF with metallic gold specular sheen
		float angle = atan(c.y, c.x);
		float facet = cos(angle * 6.0) * 0.15;
		float r = 0.82 + facet;
		float a = smoothstep(r + 0.04, r - 0.04, d);
		float spec = smoothstep(0.7, 0.0, length(c - vec2(-0.25, -0.25)));
		vec3 gold = mix(vec3(0.85, 0.65, 0.15), vec3(1.0, 0.92, 0.45), spec);
		ALBEDO = gold * COLOR.rgb * (0.8 + 0.8 * spec);
		ALPHA = a;
	} else if (COLOR.a > 0.58) {
		// Coral Barrier Node: porous calcified skeletal node with bilateral ridges
		float ridges = abs(sin(c.y * 14.0 + c.x * 6.0)) * 0.2;
		float r = 0.85 + ridges;
		float a = smoothstep(r + 0.05, r - 0.05, d);
		float core = smoothstep(0.45, 0.15, d);
		vec3 calcified = mix(vec3(0.35, 0.45, 0.55), COLOR.rgb * 1.2, core);
		ALBEDO = calcified;
		ALPHA = a;
	} else if (COLOR.a > 0.42) {
		// Armored Isopod: segmented overlapping carapace plates with lateral eyes
		vec2 p = vec2(c.x * 0.85, c.y * 1.25);
		float id = length(p);
		float a = smoothstep(1.0, 0.82, id);
		float segments = step(0.12, abs(fract(c.y * 4.5) - 0.5));
		float eyes = smoothstep(0.15, 0.0, length(abs(c) - vec2(0.35, 0.45)));
		vec3 chitin = mix(vec3(0.2, 0.12, 0.08), COLOR.rgb * 1.1, segments * 0.65);
		chitin += vec3(0.2, 0.85, 0.95) * eyes;
		ALBEDO = chitin;
		ALPHA = a;
	} else if (COLOR.a > 0.26) {
		// Stinging Siphonophore: translucent pulsing bell + waving nematocyst tendrils
		float pulse = 0.8 + 0.12 * sin(TIME * 4.0);
		float bell = smoothstep(pulse + 0.05, pulse - 0.05, length(vec2(c.x * 1.1, c.y * 0.9)));
		float tendrils = 0.0;
		if (c.y < 0.0) {
			float wave1 = sin(c.y * 16.0 + TIME * 8.0) * 0.15;
			float wave2 = sin(c.y * 12.0 - TIME * 6.0) * 0.22;
			tendrils += smoothstep(0.06, 0.0, abs(c.x - wave1 - 0.25));
			tendrils += smoothstep(0.06, 0.0, abs(c.x - wave2 + 0.25));
		}
		vec3 siph_col = mix(COLOR.rgb * 0.7, vec3(0.9, 0.3, 0.85), bell * 0.5 + tendrils * 0.8);
		ALBEDO = siph_col;
		ALPHA = clamp(bell * 0.65 + tendrils * 0.85, 0.0, 1.0);
	} else {
		// Abyssal Behemoth / Containment Drone fallback
		float a = smoothstep(1.0, 0.80, d);
		float pulse = 0.5 + 0.5 * sin(TIME * 6.0);
		vec3 boss_col = mix(COLOR.rgb, vec3(0.1, 0.8, 1.0), pulse * 0.5);
		ALBEDO = boss_col;
		ALPHA = a;
	}
}
