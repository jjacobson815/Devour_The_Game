shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

// Per-instance billboarded cosmic entities for Tiers 3-5 MultiMesh.
// INSTANCE_CUSTOM: (VisualType/255, PhaseSeed, StrainRatio, ThreatState)
uniform float layer_alpha : hint_range(0.0, 1.0) = 1.0;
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

void fragment() {
	vec2 c = (UV - vec2(0.5)) * 2.0;
	float d = length(c);
	float phi = atan(c.y, c.x);
	int vis = int(round(v_custom.x * 255.0));
	float seed = v_custom.y * 6.28318;
	float strain = clamp(v_custom.z, 0.0, 1.0);
	float threat = v_custom.w;

	vec3 col = COLOR.rgb;
	float a = smoothstep(1.0, 0.78, d);

	if (vis >= 205) {
		// Tiers 3-5 Apex cores: planetary defense core, binary pulsar dreadnought, or Great Attractor
		float rot = phi + TIME * (vis == 206 ? 2.4 : 1.1) + seed;
		float teeth = 0.78 + 0.14 * cos(rot * float(vis == 205 ? 6 : 8));
		a = smoothstep(teeth + 0.04, teeth - 0.05, d);
		float core = smoothstep(0.45, 0.06, d);
		float ring = exp(-pow((d - 0.62) * 18.0, 2.0));
		col = COLOR.rgb * (0.9 + 1.35 * ring + core) + vec3(0.45, 0.82, 1.15) * ring;
	} else if (vis >= 112) {
		// Cosmic hazards: drones, mines, flare spikes, pulsar/quasar fragments
		float prongs = float((vis % 2 == 0) ? 4 : 7);
		float r = 0.70 + 0.24 * abs(cos(phi * prongs + TIME * 2.6 + seed));
		a = smoothstep(r + 0.04, r - 0.05, d);
		float eye = smoothstep(0.32, 0.05, d);
		col = mix(COLOR.rgb, vec3(1.35, 0.45, 0.25), eye);
	} else if (vis >= 62) {
		// Tethered satellites, moons, gas filaments, spiral arms, halo clusters
		if (vis == 65 || vis == 66) {
			// Swirling gas filament / spiral arm node
			float sw = sin(phi * 2.0 - log(max(d, 0.08)) * 5.0 + TIME * 1.4 + seed);
			a = smoothstep(0.96, 0.35, d) * (0.45 + 0.55 * (0.5 + 0.5 * sw));
			col = COLOR.rgb * (0.85 + 0.75 * smoothstep(0.5, 0.0, d));
		} else {
			float band = 0.55 + 0.45 * sin(c.x * 8.0 + c.y * 5.0 + seed);
			float halo = smoothstep(0.92, 0.52, d);
			col = COLOR.rgb * (0.72 + 0.55 * band + 0.35 * halo);
		}
	} else if (vis == 30) {
		// Tier 3 OrbitalDebris: faceted irregular metallic rock/asteroid SDF with craters
		float jag = 0.74 + 0.16 * cos(phi * 5.0 + seed) + 0.08 * sin(phi * 3.0 - seed * 2.0);
		a = smoothstep(jag + 0.05, jag - 0.04, d);
		float ridge = 0.55 + 0.45 * sin(c.x * 7.0 + c.y * 6.0 + seed);
		float highlight = smoothstep(0.75, 0.15, length(c - vec2(-0.25, -0.25)));
		col = COLOR.rgb * (0.65 + 0.55 * ridge) + vec3(0.45, 0.55, 0.75) * highlight * 0.4;
	} else if (vis == 31) {
		// Tier 3 SatComponent: angular hexagonal/rectangular solar wing + glowing cyan core
		float ca = cos(seed);
		float sa = sin(seed);
		vec2 rc = mat2(vec2(ca, -sa), vec2(sa, ca)) * c;
		float box_d = max(abs(rc.x) * 0.9, abs(rc.y) * 1.45);
		a = smoothstep(0.85, 0.72, box_d);
		float grid_uv = step(0.14, abs(fract(rc.x * 3.5) - 0.5));
		float node = exp(-dot(rc, rc) * 14.0);
		col = COLOR.rgb * (0.5 + 0.45 * grid_uv) + vec3(0.3, 0.95, 1.2) * node;
	} else if (vis == 32) {
		// Tier 4 SolarPlasma: turbulent coronal flare prominence with bright fiery core
		float flare = 0.76 + 0.18 * sin(phi * 3.0 + TIME * 4.5 + seed) + 0.09 * cos(phi * 7.0 - TIME * 6.0);
		a = smoothstep(flare + 0.08, flare * 0.35, d);
		float core = exp(-d * d * 4.5);
		col = mix(COLOR.rgb * 1.1, vec3(1.45, 0.95, 0.45), core);
	} else if (vis == 33) {
		// Tier 4 PlanetoidChunk: cracked rocky planetoid with glowing magma fissures
		float crust = 0.80 + 0.12 * cos(phi * 4.0 + seed * 1.7);
		a = smoothstep(crust + 0.04, crust - 0.04, d);
		float fissure = smoothstep(0.82, 0.98, abs(sin(c.x * 6.5 + sin(c.y * 5.0 + seed))));
		col = mix(COLOR.rgb * 0.72, vec3(1.35, 0.42, 0.12), fissure);
	} else if (vis == 34) {
		// Tier 5 DarkMatterNode: dark obsidian core surrounded by glowing violet Einstein halo
		float obsidian = smoothstep(0.45, 0.36, d);
		float halo_ring = exp(-pow((d - 0.60) * 10.0, 2.0));
		float outer = smoothstep(0.98, 0.48, d);
		a = clamp(obsidian + halo_ring + outer * 0.35, 0.0, 1.0);
		col = mix(COLOR.rgb * (0.55 + 1.35 * halo_ring), vec3(0.04, 0.02, 0.08), obsidian);
	} else if (vis == 35) {
		// Tier 5 VoidFilament: miniature spiral protogalaxy cluster with luminous core
		float spin_ang = phi + TIME * 1.8 + seed;
		float arms_spiral = 0.5 + 0.5 * sin(spin_ang * 2.0 - log(max(d, 0.06)) * 6.0);
		float core = exp(-d * d * 8.0);
		float disk = smoothstep(0.95, 0.25, d) * (0.28 + 0.72 * arms_spiral);
		a = clamp(disk + core, 0.0, 1.0);
		col = COLOR.rgb * (0.65 + 0.85 * arms_spiral) + vec3(0.95, 0.92, 1.25) * core;
	} else {
		// Generic cosmic sparkle fallback
		float sparkle = 0.65 + 0.35 * sin(TIME * 3.5 + seed * 3.0);
		float core = smoothstep(0.55, 0.05, d);
		col = COLOR.rgb * (0.7 + 0.7 * core) * sparkle;
	}

	// Tidal strain fracture veins when being stretched/pulled apart
	if (strain > 0.05) {
		float cracks = smoothstep(0.75, 0.98, abs(sin(phi * 6.0 + d * 12.0 + seed * 4.0))) * strain;
		col = mix(col, vec3(1.5, 0.85, 0.3), cracks * 0.85);
	}

	// 3-state Threat Rim silhouette: emerald/cyan edible vs amber neutral vs crimson threat
	float rim = smoothstep(0.68, 0.92, d) * smoothstep(1.0, 0.86, d);
	vec3 rim_col = threat < 0.25 ? vec3(0.2, 1.15, 0.75) : (threat < 0.75 ? vec3(1.1, 0.78, 0.25) : vec3(1.25, 0.2, 0.28));
	col += rim_col * rim * (threat > 0.75 ? 0.85 : 0.45);

	ALBEDO = col;
	ALPHA = a * layer_alpha;
}
