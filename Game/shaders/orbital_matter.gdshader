shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, shadows_disabled;

// Tier 3 ("Terrestrial & Orbital Grid") PBR MultiMesh shader for satellites,
// capacitors, tectonic hulls, magnetic pylons, defense interceptors, and EMP mines.
// INSTANCE_CUSTOM: (VisualType/255, RandomSeed, StrainRatio, CanEatFlag)
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float metallic_factor : hint_range(0.0, 1.0) = 0.78;
uniform float roughness_factor : hint_range(0.05, 1.0) = 0.26;
uniform vec3 solar_panel_tint : source_color = vec3(0.14, 0.42, 0.88);
uniform vec3 capacitor_emissive : source_color = vec3(0.24, 0.92, 1.0);
uniform vec2 primary_attractor_pos = vec2(0.0);
uniform vec3 primary_light_color : source_color = vec3(1.0, 0.85, 0.48);
uniform float tier_index = 3.0;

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
	MODELVIEW_MATRIX = mat4(
		vec4(rx.x * sx, rx.y * sx, 0.0, 0.0),
		vec4(0.0, 0.0, 1.0, 0.0),
		vec4(rz.x * sz, rz.y * sz, 0.0, 0.0),
		vec4(view_pos, 1.0)
	);
}

float sd_box(vec2 p, vec2 b) {
	vec2 d = abs(p) - b;
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
}

void fragment() {
	vec2 c = (UV - vec2(0.5)) * 2.0;
	float d = length(c);
	float phi = atan(c.y, c.x);
	int vis = int(round(v_custom.x * 255.0));
	float seed = v_custom.y * 6.28318;
	float strain = clamp(v_custom.z, 0.0, 1.0);
	float can_eat = v_custom.w;

	vec3 base_col = COLOR.rgb;
	vec3 emissive = vec3(0.0);
	float alpha = 0.0;
	float met = metallic_factor;
	float rgh = roughness_factor;

	if (vis == 30) {
		// OrbitalSatellite: central metallic bus + twin solar-array wings
		float core_box = sd_box(c, vec2(0.24, 0.30));
		float wing_l = sd_box(c - vec2(-0.56, 0.0), vec2(0.28, 0.16));
		float wing_r = sd_box(c - vec2(0.56, 0.0), vec2(0.28, 0.16));
		float wing_mask = max(smoothstep(0.04, -0.02, wing_l), smoothstep(0.04, -0.02, wing_r));
		float body_mask = smoothstep(0.04, -0.02, core_box);
		float panel_grid = 0.78 + 0.22 * step(0.18, fract(c.x * 6.0));
		alpha = max(body_mask, wing_mask);
		base_col = mix(base_col, solar_panel_tint * panel_grid, wing_mask * (1.0 - body_mask));
		emissive = capacitor_emissive * body_mask * 0.28;
	} else if (vis == 31) {
		// CapacitorCluster: glowing cyan-gold energy core cylinder
		float body_mask = smoothstep(0.78, 0.62, d);
		float ring = exp(-pow((d - 0.50) * 14.0, 2.0));
		float pulse = 0.75 + 0.25 * sin(TIME * 4.2 + seed);
		alpha = body_mask;
		emissive = mix(capacitor_emissive, vec3(1.0, 0.80, 0.28), 0.35) * (ring * 1.4 + smoothstep(0.38, 0.0, d)) * pulse;
	} else if (vis == 62) {
		// TectonicPlateNode: armored octagonal titanium bulkhead slab
		float hex_r = 0.84 - 0.12 * abs(cos(phi * 4.0));
		alpha = smoothstep(hex_r + 0.05, hex_r - 0.05, d);
		float seam = exp(-pow((d - 0.54) * 18.0, 2.0));
		rgh = 0.42;
		emissive = mix(vec3(0.95, 0.65, 0.22), vec3(1.0, 0.25, 0.18), strain) * seam * (0.4 + 0.9 * strain);
	} else if (vis == 63) {
		// MagneticPylon: induction coil ring + glowing tether core
		float outer = smoothstep(0.92, 0.78, d);
		float coil = exp(-pow((d - 0.62) * 14.0, 2.0)) * (0.65 + 0.35 * sin(phi * 6.0 + TIME * 3.0 + seed));
		alpha = outer;
		emissive = capacitor_emissive * (coil * 1.35 + smoothstep(0.32, 0.04, d) * 0.95);
	} else if (vis == 112) {
		// DefenseFleetInterceptor: swept delta-wing hull + thruster glow
		float wing = sd_box(vec2(c.x, c.y * (1.1 + max(0.0, c.x) * 0.75)), vec2(0.68, 0.42));
		alpha = smoothstep(0.06, -0.04, wing);
		float nose = smoothstep(0.32, 0.0, length(c - vec2(0.42, 0.0)));
		emissive = mix(vec3(1.0, 0.36, 0.18), vec3(0.30, 0.92, 1.0), can_eat) * (nose * 0.9 + 0.35);
	} else if (vis == 113) {
		// EmpContainmentMine: spiked orbital hazard mine with pulsing EMP ring
		float spikes = 0.66 + 0.26 * abs(cos(phi * 6.0 + TIME * 2.2 + seed));
		alpha = smoothstep(spikes + 0.04, spikes - 0.04, d);
		float pulse = 0.65 + 0.35 * sin(TIME * 5.0 + seed);
		emissive = vec3(0.45, 0.82, 1.0) * smoothstep(0.44, 0.05, d) * pulse * 1.25;
	} else if (vis == 205 || vis == 208) {
		// PlanetaryAegisGrid / OrbitalCoreReactor fallback multi-mesh disc
		float rot = phi + TIME * (vis == 208 ? 2.2 : 0.9);
		float shape = 0.84 + 0.10 * cos(rot * 8.0);
		alpha = smoothstep(shape + 0.04, shape - 0.04, d);
		float ring = exp(-pow((d - 0.62) * 14.0, 2.0));
		emissive = (vis == 208 ? vec3(0.35, 0.95, 1.0) : vec3(1.0, 0.72, 0.25)) * (ring * 1.4 + smoothstep(0.38, 0.05, d));
	} else {
		alpha = smoothstep(0.95, 0.70, d);
		emissive = base_col * 0.25;
	}

	float glint = 0.80 + 0.20 * max(0.0, dot(normalize(c + vec2(1e-4)), vec2(-0.6, -0.8)));
	ALBEDO = base_col * glint;
	METALLIC = met;
	ROUGHNESS = rgh;
	EMISSION = emissive * layer_alpha;
	ALPHA = alpha * clamp(layer_alpha, 0.0, 1.0);
}
