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

	if (COLOR.a > 0.88) {
		// Translucent lipid vesicle with cyan outer membrane rim and off-center emerald nucleus
		float a = smoothstep(1.0, 0.80, d);
		vec3 interior = 0.35 * COLOR.rgb;
		vec3 rim = smoothstep(0.55, 0.82, d) * 0.95 * COLOR.rgb;
		vec3 nucleus = smoothstep(0.32, 0.12, length(c - vec2(-0.18, -0.15))) * vec3(0.1, 0.55, 0.45);
		ALBEDO = interior + rim + nucleus;
		ALPHA = a * (0.55 + 0.45 * smoothstep(0.5, 0.85, d));
	} else if (COLOR.a > 0.72) {
		// Bilobed membrane node with soft outer bridge halo and bright core
		float a = smoothstep(1.0, 0.80, d);
		float halo = smoothstep(0.95, 0.65, d);
		float core = smoothstep(0.42, 0.15, d);
		ALBEDO = COLOR.rgb * (0.75 + 0.55 * halo + 1.1 * core);
		ALPHA = clamp(a * (0.35 + 0.65 * halo + core), 0.0, 1.0);
	} else if (COLOR.a > 0.58) {
		// Oval capsule SDF with dark amber interior, bright golden outer wall, and zig-zag cristae stripes
		vec2 p = vec2(c.x * 0.75, c.y * 1.15);
		float cd = length(p);
		float a = smoothstep(1.0, 0.82, cd);
		float wall = smoothstep(0.58, 0.82, cd);
		float cristae = step(0.1, sin(c.x * 18.0 + sin(c.y * 6.0) * 2.5 + TIME * 4.0)) * smoothstep(0.75, 0.25, cd);
		vec3 baseCol = mix(vec3(0.45, 0.16, 0.04), COLOR.rgb * 1.15, wall);
		ALBEDO = mix(baseCol, COLOR.rgb * 1.25, cristae * 0.85);
		ALPHA = a;
	} else if (COLOR.a > 0.42) {
		// Pulsing green-gold concentric ring + specular core
		float a = smoothstep(1.0, 0.82, d);
		float pulse = 0.65 + 0.18 * sin(TIME * 5.0);
		float ring = smoothstep(0.08, 0.0, abs(d - pulse));
		float spec = smoothstep(0.85, 0.0, length(c - vec2(-0.22, -0.22)));
		ALBEDO = COLOR.rgb * (0.95 + 0.75 * spec + 1.2 * ring);
		ALPHA = a;
	} else if (COLOR.a > 0.26) {
		// Bubbling distorted acid sphere
		float phi = atan(c.y, c.x);
		float r = 0.84 + 0.08 * sin(phi * 5.0 + TIME * 6.0) + 0.05 * cos(phi * 3.0 - TIME * 4.5);
		float a = smoothstep(r + 0.04, r - 0.04, d);
		float inner = smoothstep(0.15, 0.75, d / r);
		float boil = 0.5 + 0.5 * sin(d * 14.0 - TIME * 8.0);
		ALBEDO = COLOR.rgb * (0.75 + 0.55 * inner + 0.35 * boil);
		ALPHA = a;
	} else {
		// Spiky icosahedral phage
		float phi = atan(c.y, c.x);
		float r = 0.78 + 0.18 * abs(cos(phi * 9.0 + TIME * 4.0));
		float a = smoothstep(r + 0.04, r - 0.04, d);
		ALBEDO = COLOR.rgb * (0.85 + 0.55 * (1.0 - d)) + vec3(1.0, 0.4, 0.6) * smoothstep(0.35, 0.0, d);
		ALPHA = a;
	}
}
