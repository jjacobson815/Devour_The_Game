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
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
// These sprites are unshaded, so this keeps them out of the glow range and level with lit models.
uniform float brightness = 0.42;
varying vec4 v_custom;

void vertex() {
	v_custom = INSTANCE_CUSTOM;
	float sx = length(MODEL_MATRIX[0].xyz);
	float sz = length(MODEL_MATRIX[2].xyz);
	vec2 stretch_dir = sx > 1e-4 ? normalize(vec2(MODEL_MATRIX[0].x, MODEL_MATRIX[0].z)) : vec2(1.0, 0.0);
	vec3 view_pos = (VIEW_MATRIX * MODEL_MATRIX[3]).xyz;
	vec2 vr = (VIEW_MATRIX * vec4(stretch_dir.x, 0.0, stretch_dir.y, 0.0)).xy;
	float vlen = length(vr);
	vec2 rx = vlen > 1e-4 ? vr / vlen : vec2(1.0, 0.0);
	vec2 rz = vec2(rx.y, -rx.x);
	// Slide the sprite along the view ray towards the camera: same place and size on screen, but clear of the ground.
	float k = 1.0 - min(0.6, max(sx, sz) * 0.55 / max(0.01, length(view_pos)));
	view_pos *= k;
	sx *= k;
	sz *= k;
	MODELVIEW_MATRIX = mat4(
		vec4(rx.x * sx, rx.y * sx, 0.0, 0.0),
		vec4(0.0, 0.0, 1.0, 0.0),
		vec4(rz.x * sz, rz.y * sz, 0.0, 0.0),
		vec4(view_pos, 1.0)
	);
}

void fragment() {
	vec2 c = (UV - vec2(0.5)) * 2.0;
	float d = length(c);

	if (COLOR.a > 0.88) {
		// Schooling Krill: streamlined fish/krill silhouette contained cleanly inside the UV quad
		float fin_wave = sin(c.x * 9.0 + TIME * 12.0) * 0.10 * smoothstep(1.0, 0.25, abs(c.x));
		float taper = mix(1.25, 2.1, smoothstep(-0.3, 0.9, c.x));
		vec2 p = vec2(c.x * 1.08, (c.y + fin_wave) * taper);
		float kd = length(p);
		float a = smoothstep(0.96, 0.72, kd);
		float eye = smoothstep(0.14, 0.0, length(vec2(c.x + 0.42, c.y - 0.10)));
		vec3 body_col = mix(COLOR.rgb * 0.95, vec3(0.95, 1.0, 1.0), eye * 0.85);
		float rim = smoothstep(0.38, 0.86, kd) * 0.65;
		ALBEDO = body_col + rim * COLOR.rgb;
		ALPHA = a * (0.72 + 0.28 * eye);
	} else if (COLOR.a > 0.72) {
		// Pyrite Mineral Nugget: faceted angular crystal SDF with metallic gold specular sheen
		float angle = atan(c.y, c.x);
		float facet = cos(angle * 6.0) * 0.12;
		float r = 0.78 + facet;
		float a = smoothstep(r + 0.04, r - 0.04, d);
		float spec = smoothstep(0.7, 0.0, length(c - vec2(-0.25, -0.25)));
		vec3 gold = mix(vec3(0.85, 0.65, 0.15), vec3(1.0, 0.92, 0.45), spec);
		ALBEDO = gold * COLOR.rgb * (0.8 + 0.8 * spec);
		ALPHA = a;
	} else if (COLOR.a > 0.58) {
		// Coral Barrier Node: porous calcified skeletal node with bilateral ridges
		float ridges = abs(sin(c.y * 12.0 + c.x * 6.0)) * 0.14;
		float r = 0.76 + ridges;
		float a = smoothstep(r + 0.04, r - 0.04, d);
		float core = smoothstep(0.45, 0.15, d);
		vec3 calcified = mix(vec3(0.35, 0.45, 0.55), COLOR.rgb * 1.2, core);
		ALBEDO = calcified;
		ALPHA = a;
	} else if (COLOR.a > 0.42) {
		// Armored Isopod: segmented overlapping carapace plates with lateral eyes
		vec2 p = vec2(c.x * 1.08, c.y * 1.45);
		float id = length(p);
		float a = smoothstep(0.96, 0.78, id);
		float segments = step(0.12, abs(fract(c.y * 4.5) - 0.5));
		float eyes = smoothstep(0.15, 0.0, length(abs(c) - vec2(0.32, 0.35)));
		vec3 chitin = mix(vec3(0.2, 0.12, 0.08), COLOR.rgb * 1.1, segments * 0.65);
		chitin += vec3(0.2, 0.85, 0.95) * eyes;
		ALBEDO = chitin;
		ALPHA = a;
	} else if (COLOR.a > 0.26) {
		// Deep-Sea Physonect Siphonophore (Colonial Glass-Rope with Pneumatophore & Bioluminescent Gastrozooids)
		// Aspect ratio: elongated horizontal stem (~3:1), c in [-1.0, 1.0]

		// 1. Serpentine S-curve spine waving with oceanic current
		float stem_wave = sin(c.x * 3.4 - TIME * 1.8) * 0.18 + cos(c.x * 1.6 + TIME * 0.9) * 0.08;
		float dy = c.y - stem_wave;

		// 2. Leading Head (Pneumatophore float & Nectophore bells) at left (c.x in [-0.95, -0.55])
		vec2 head_uv = vec2((c.x + 0.75) * 4.2, dy * 3.5);
		float float_sdf = length(vec2(head_uv.x * 0.75, head_uv.y * 1.25));
		float float_glow = smoothstep(0.75, 0.0, float_sdf);
		// Twin translucent nectophore bell lobes flaring above and below
		float bell_top = smoothstep(0.65, 0.08, length(head_uv - vec2(0.28, 0.52)));
		float bell_bot = smoothstep(0.65, 0.08, length(head_uv - vec2(0.28, -0.52)));
		float head_bells = max(bell_top, bell_bot) * smoothstep(-0.95, -0.65, c.x) * smoothstep(-0.45, -0.65, c.x);

		// 3. Central Siphosome (Glass bead chain along the undulating stem)
		float stem_mask = smoothstep(-0.72, -0.55, c.x) * smoothstep(0.95, 0.75, c.x);
		float stem_dist = abs(dy);
		float glass_beads = cos(c.x * 44.0) * 0.5 + 0.5;
		float stem_thickness = 0.055 + 0.035 * glass_beads;
		float stem_body = smoothstep(stem_thickness, 0.0, stem_dist) * stem_mask;
		float stem_rim = smoothstep(stem_thickness, stem_thickness * 0.4, stem_dist) * stem_mask;

		// 4. Bioluminescent Photophores along the spine
		float node_dots = pow(max(0.0, cos(c.x * 32.0 + 0.4)), 16.0) * stem_mask;
		float node_glow = smoothstep(0.04, 0.0, stem_dist) * node_dots;

		// 5. Fiery Orange Gastrozooids (Feeding polyps clustered along the underside of the stem)
		float zooid_hang = 0.0;
		if (dy < 0.0 && c.x > -0.65 && c.x < 0.85) {
			float cluster = pow(max(0.0, sin(c.x * 9.5 + 1.2)), 2.2);
			float zooid_wave = sin(dy * 22.0 + c.x * 14.0 + TIME * 3.5) * 0.05;
			float zooid_reach = 0.24 * cluster + 0.07;
			zooid_hang = smoothstep(zooid_reach, 0.0, abs(dy) - zooid_wave) * cluster;
		}

		// 6. Trailing Stinging Tentilla (Delicate white/cyan filaments drifting down)
		float tentilla = 0.0;
		if (dy < -0.03 && c.x > -0.62 && c.x < 0.90) {
			float t_wave1 = sin(dy * 30.0 - c.x * 16.0 + TIME * 4.0) * 0.035;
			float t_wave2 = sin(dy * 24.0 + c.x * 20.0 - TIME * 3.2) * 0.035;
			float filament1 = smoothstep(0.02, 0.0, abs(fract(c.x * 18.0) - 0.5 - t_wave1));
			float filament2 = smoothstep(0.02, 0.0, abs(fract(c.x * 14.0 + 0.3) - 0.5 - t_wave2));
			float falloff = smoothstep(-0.48, -0.05, dy);
			tentilla = (filament1 + filament2) * falloff * stem_mask;
		}

		// Ethereal Bioluminescent Color Palette
		vec3 cyan_head = vec3(0.25, 0.96, 0.88);
		vec3 glass_col = vec3(0.72, 0.86, 1.0);
		vec3 photophore_col = mix(vec3(0.2, 1.0, 0.7), vec3(1.0, 0.65, 0.15), sin(c.x * 16.0) * 0.5 + 0.5);
		vec3 zooid_col = vec3(1.0, 0.42, 0.14);
		vec3 tentacle_col = vec3(0.85, 0.92, 1.0);

		vec3 final_col = vec3(0.0);
		final_col += cyan_head * (float_glow * 1.5);
		final_col += glass_col * (head_bells * 0.85 + stem_body * 0.65 + stem_rim * 0.75);
		final_col += photophore_col * (node_glow * 2.5);
		final_col += zooid_col * (zooid_hang * 1.85);
		final_col += tentacle_col * (tentilla * 1.25);

		final_col = mix(final_col, COLOR.rgb * 1.2, 0.12);

		float alpha_total = clamp(
			float_glow * 0.95 +
			head_bells * 0.65 +
			stem_body * 0.65 +
			stem_rim * 0.45 +
			node_glow * 1.0 +
			zooid_hang * 0.95 +
			tentilla * 0.75,
			0.0, 1.0
		);

		ALBEDO = final_col;
		ALPHA = alpha_total;
	} else {
		// Abyssal Behemoth and its severed limbs: a ribbed mantle with eight curling arms round a lit maw.
		float phi = atan(c.y, c.x);
		float curl = phi + d * 1.5 - TIME * 0.22 + sin(TIME * 0.9 + d * 4.0) * 0.10;
		float arms = pow(0.5 + 0.5 * cos(curl * 8.0), 0.85);
		float edge = mix(0.50, 0.97, arms);
		float a = smoothstep(edge + 0.035, edge - 0.035, d);
		float mantle = smoothstep(0.60, 0.46, d);
		float ribs = 0.5 + 0.5 * sin(curl * 24.0);
		float spots = smoothstep(0.55, 0.85, sin(phi * 11.0 + d * 21.0) * sin(phi * 5.0 - d * 33.0) + 0.35);
		float suckers = smoothstep(0.5, 0.9, sin(d * 46.0)) * smoothstep(0.55, 0.75, arms) * (1.0 - mantle);
		vec3 flesh = mix(COLOR.rgb * 0.30, COLOR.rgb * 0.95, 0.35 * ribs + 0.45 * mantle);
		flesh = mix(flesh, vec3(0.30, 0.10, 0.34), spots * 0.55 * mantle);
		flesh += vec3(0.95, 0.62, 0.70) * suckers * 0.55;
		float pulse = 0.5 + 0.5 * sin(TIME * 2.2);
		float maw = smoothstep(0.23, 0.17, d);
		float teeth = smoothstep(0.17, 0.21, d) * smoothstep(0.30, 0.25, d + 0.05 * cos(phi * 14.0));
		flesh = mix(flesh, vec3(0.04, 0.01, 0.05), maw);
		flesh += vec3(1.0, 0.62, 0.40) * teeth * (0.9 + 0.8 * pulse) + vec3(0.9, 0.18, 0.40) * smoothstep(0.12, 0.0, d) * (0.6 + pulse);
		ALBEDO = flesh * 1.5;
		ALPHA = a;
	}

	float strain = clamp(v_custom.z, 0.0, 1.0);
	if (strain > 0.05) {
		float phi = atan(c.y, c.x);
		float cracks = smoothstep(0.75, 0.98, abs(sin(phi * 6.0 + d * 12.0 + v_custom.y * 25.0))) * strain;
		ALBEDO = mix(ALBEDO, vec3(0.35, 1.35, 1.5), cracks * 0.85);
	}
	float threat = v_custom.w;
	float rim = smoothstep(0.70, 0.92, d) * smoothstep(1.0, 0.86, d);
	vec3 rim_col = threat < 0.25 ? vec3(0.2, 1.1, 0.8) : (threat < 0.75 ? vec3(1.05, 0.75, 0.2) : vec3(1.25, 0.2, 0.28));
	ALBEDO += rim_col * rim * (threat > 0.75 ? 0.8 : 0.35);
	// A soft key light from the upper left gives the flat sprites the volume of Area 1's lit models.
	float dome = sqrt(max(0.0, 1.0 - min(d * d, 1.0)));
	float key = clamp(dot(normalize(vec3(c.x, -c.y, dome + 0.25)), normalize(vec3(-0.45, 0.60, 0.66))), 0.0, 1.0);
	ALBEDO *= brightness * (0.45 + 0.85 * key);
	ALPHA *= layer_alpha;
}
