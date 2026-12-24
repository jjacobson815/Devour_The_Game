// Shared body for the per-area model shaders. The including file sets the palette macros first.
// Vertex data comes from art/meshlib.py:
//   COLOR.rgb sRGB albedo, COLOR.a glow | UV gloss, clearness | UV2 sway (0.5 = none), phase
// INSTANCE_CUSTOM: seed, motion speed + 8 * cue, strain (0..1), brightness
// cue: 0 none, 1 edible now, 2 still too heavy, 3 dangerous. Edible keeps its full light with a teal edge, too heavy goes
// dark inside an amber edge, dangerous gets a red edge. Brightness differs as well as colour, so it also reads in greyscale.

uniform float layer_alpha = 1.0;
uniform vec3 primary_attractor_pos = vec3(0.0);
uniform vec3 primary_light_color : source_color = vec3(1.0, 0.55, 0.12);
uniform float attractor_reach = 150.0;
uniform int motion = 0;          // 0 still 1 swim 2 crawl 3 spin 4 jelly 5 tumble 6 sway 7 disc 8 boil
uniform float motion_gain = 1.0;
uniform float prominence = 1.0;  // enemies above 1, scenery below: keeps the read order player > enemy > food > scenery
uniform float glow_energy = 1.0;
uniform float flash = 0.0;
uniform vec4 solo = vec4(0.0);     // stands in for INSTANCE_CUSTOM on single meshes (bosses)

#ifdef SEE_THROUGH
uniform vec4 player_pos = vec4(0.0); // drawn position; w = 1 turns the dissolve on
uniform float see_unit = 1.0; // drawn units per metre: 1 in the campaign, larger where the area is drawn at simulation size
#endif

varying vec3 v_world;
varying flat vec4 v_inst;
varying vec2 v_sway;
varying flat float v_cue;

mat3 spin_y(float a) { float c = cos(a), s = sin(a); return mat3(vec3(c, 0.0, -s), vec3(0.0, 1.0, 0.0), vec3(s, 0.0, c)); }
mat3 spin_x(float a) { float c = cos(a), s = sin(a); return mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, c, s), vec3(0.0, -s, c)); }

void vertex() {
	v_inst = solo.w > 0.0 ? solo : INSTANCE_CUSTOM;
	v_cue = floor(v_inst.y / 8.0);
	v_inst.y -= v_cue * 8.0;
	float seed = v_inst.x;
	float t = TIME * v_inst.y + seed * 41.0;
	float strain = v_inst.z;
	float sway = (UV2.x * 2.0 - 1.0) * motion_gain;
	float ph = UV2.y;
	v_sway = vec2(sway, ph);
	if (motion == 1) {
		VERTEX.x += sin(t * 7.0 - ph * 7.5) * sway * 0.11;
		VERTEX.y += cos(t * 5.0 - ph * 6.0) * sway * 0.03;
	} else if (motion == 2) {
		float a = t * 8.0 + ph * 6.28318;
		VERTEX.z += cos(a) * sway * 0.08;
		VERTEX.y += max(sin(a), 0.0) * abs(sway) * 0.07;
	} else if (motion == 3) {
		mat3 m = spin_y(t * 0.9);
		VERTEX = m * VERTEX;
		NORMAL = m * NORMAL;
	} else if (motion == 4) {
		float beat = sin(t * 2.6);
		float bell = 1.0 - min(abs(sway) * 3.0, 1.0);
		VERTEX.xz *= 1.0 + 0.10 * beat * bell;
		VERTEX.y *= 1.0 - 0.08 * beat * bell;
		VERTEX.x += sin(t * 2.6 - ph * 6.0) * sway * 0.10;
		VERTEX.z += cos(t * 2.1 - ph * 5.0) * sway * 0.07;
	} else if (motion == 5) {
		mat3 m = spin_y(t * 0.35) * spin_x(t * 0.23);
		VERTEX = m * VERTEX;
		NORMAL = m * NORMAL;
	} else if (motion == 6) {
		vec3 o = MODEL_MATRIX[3].xyz;
		float a = TIME * 1.1 + ph * 6.28318 + o.x * 0.05 + o.z * 0.04;
		VERTEX.x += sin(a) * sway * 0.07;
		VERTEX.z += cos(a * 0.8) * sway * 0.05;
	} else if (motion == 7) {
		// Inner parts of a disc turn faster than the rim, and pulling on it unwinds the arms.
		float r = length(VERTEX.xz);
		mat3 m = spin_y(t * 0.55 + strain * r * 3.0);
		VERTEX = m * VERTEX;
		NORMAL = m * NORMAL;
	} else if (motion == 8) {
		VERTEX += NORMAL * sin(t * 3.0 + ph * 6.28318) * sway * 0.05;
	}
	float shiver = strain * strain * 0.02;
	VERTEX.x += sin(TIME * 43.0 + ph * 30.0 + seed * 9.0) * shiver;
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
#ifdef SEE_THROUGH
	// Same dissolve as the plain walls in abyssal_seabed: whatever stands between the camera and the player thins out.
	vec3 pv = (VIEW_MATRIX * vec4(player_pos.xyz, 1.0)).xyz;
	float in_front = smoothstep(0.1, 0.8, (VERTEX.z - pv.z) / see_unit) * smoothstep(0.15, 0.5, (v_world.y - player_pos.y) / see_unit);
	float hide = player_pos.w * in_front * smoothstep(3.6, 1.7, length(VERTEX.xy / VERTEX.z * pv.z - pv.xy) / see_unit) * 0.86;
	if (hide > fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))))) discard;
#endif
	vec3 n = normalize(NORMAL);
	vec3 v = normalize(VIEW);
	vec3 wn = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
	vec3 wv = normalize((INV_VIEW_MATRIX * vec4(v, 0.0)).xyz);
	vec3 base = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));
	float glow = clamp(COLOR.a, 0.0, 1.0);
	float gloss = UV.x;
	float clear = UV.y;

	float key = clamp(dot(wn, KEY_DIR) * 0.62 + 0.38, 0.0, 1.0);
	key *= key;
	vec3 light = KEY_COLOR * key + mix(GROUND_COLOR, SKY_COLOR, wn.y * 0.5 + 0.5);

	// The player lights what it is about to swallow.
	vec3 to_hole = primary_attractor_pos - v_world;
	float near = 1.0 - clamp(length(to_hole) / attractor_reach, 0.0, 1.0);
	light += primary_light_color * near * near * (0.35 + 1.4 * max(dot(wn, normalize(to_hole + vec3(0.0, 0.001, 0.0))), 0.0));

	float ndv = clamp(dot(n, v), 0.0, 1.0);
	float rim = pow(1.0 - ndv, 3.4);
	float spec = pow(max(dot(wn, normalize(KEY_DIR + wv)), 0.0), mix(14.0, 60.0, gloss)) * gloss;

	vec3 c = base * light;
	c += rim * RIM_COLOR * (0.16 + 0.30 * wn.y * wn.y) * (0.35 + base * 1.3);
	c += spec * KEY_COLOR * 0.9;
#ifdef FILM_SHEEN
	c += (0.5 + 0.5 * cos(6.28318 * (vec3(0.0, 0.33, 0.67) + ndv * 1.6 + v_inst.x))) * rim * gloss * FILM_SHEEN;
#endif
	// Clear bodies: dark through the middle, bright at the edge, with a core that follows the eye.
	vec3 jelly = base * (0.10 + 1.5 * rim) + base * pow(ndv, 9.0) * 1.7 + CORE_COLOR * pow(ndv, 40.0) * 2.2 + spec * vec3(1.2);
	c = mix(c, jelly, clear);
	c *= v_inst.w * prominence;

	float pulse = 0.86 + 0.14 * sin(TIME * 2.3 + v_inst.x * 40.0 + v_sway.y * 6.28318);
	c += base * glow * (1.5 + 1.4 * v_inst.z) * glow_energy * pulse * mix(0.55, 1.0, prominence);
	if (v_cue > 0.5) {
		vec3 cue = v_cue < 1.5 ? vec3(0.10, 0.62, 0.46) : (v_cue < 2.5 ? vec3(0.62, 0.40, 0.08) : vec3(1.0, 0.10, 0.14));
		bool heavy = v_cue > 1.5 && v_cue < 2.5;
		if (heavy) c *= 0.07;
		// The heavy edge is thin, so the dark body stays the larger part.
		c += cue * (heavy ? smoothstep(0.62, 0.95, 1.0 - ndv) * 1.1 : smoothstep(0.30, 0.95, 1.0 - ndv) * (v_cue > 2.5 ? 0.85 : 0.40));
	}
	c = mix(c, vec3(2.2), flash);
	ALBEDO = c;
#ifdef AFTER_WARNINGS
	ALPHA = 1.0; // solid, but drawn in the transparent pass so ground warnings cannot cover it
#endif
}
