shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
// Rising puffs above each black smoker. One quad per puff; INSTANCE_CUSTOM = seed, rise height, start size, warmth
uniform vec3 smoke_color : source_color = vec3(0.42, 0.52, 0.58);
uniform vec3 ember_color : source_color = vec3(1.0, 0.36, 0.08);
varying float v_life;
varying float v_seed;

void vertex() {
	v_seed = INSTANCE_CUSTOM.x;
	v_life = fract(TIME * 0.16 + v_seed);
	vec3 at = (MODEL_MATRIX * vec4(0.0, v_life * INSTANCE_CUSTOM.y, 0.0, 1.0)).xyz;
	float unit = length(MODEL_MATRIX[0].xyz);
	at.x += (sin(v_life * 5.0 + v_seed * 40.0) * 0.12 + v_life * 0.35) * INSTANCE_CUSTOM.y * unit;
	float size = INSTANCE_CUSTOM.z * (0.45 + 1.7 * v_life) * unit;
	float a = v_seed * 6.28 + TIME * 0.25;
	vec2 q = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * VERTEX.xy * size;
	VERTEX = (VIEW_MATRIX * vec4(at, 1.0)).xyz + vec3(q, 0.0);
	MODELVIEW_MATRIX = mat4(1.0);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	// Three overlapping lobes make a billow rather than a disc.
	float a = v_seed * 37.0;
	float d = min(length(p), min(length(p - 0.38 * vec2(cos(a), sin(a))) + 0.14, length(p - 0.42 * vec2(cos(a + 2.3), sin(a + 2.3))) + 0.20));
	float body = smoothstep(0.62, 0.05, d) * smoothstep(1.0, 0.8, length(p));
	ALBEDO = mix(ember_color * 0.9, smoke_color, smoothstep(0.0, 0.22, v_life)) * (0.75 + 0.45 * (0.5 - 0.5 * p.y));
	ALPHA = body * smoothstep(0.0, 0.08, v_life) * (1.0 - v_life) * 0.85;
}
