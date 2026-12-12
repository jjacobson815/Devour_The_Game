shader_type spatial;
// Occlusion "x-ray" silhouette for the player vortex (playtest finding F-03).
// Drawn with depth testing disabled, but only where opaque geometry (tissue bridges, foreground tendrils)
// sits in front of the vortex: the ring's view depth is compared against the scene depth buffer.
// When the vortex is unobstructed this shader outputs nothing, so the hero look is untouched.
render_mode unshaded, blend_mix, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D u_depth_tex : hint_depth_texture, filter_nearest;
uniform vec4 u_ring_color : source_color = vec4(0.55, 0.95, 1.0, 1.0);
uniform vec4 u_core_color : source_color = vec4(1.0, 0.80, 0.42, 1.0);
uniform float u_ring_radius : hint_range(0.3, 0.95) = 0.78;   // in quad-local units (edge = 1.0)
uniform float u_ring_width : hint_range(0.01, 0.2) = 0.07;
uniform float u_opacity : hint_range(0.0, 1.0) = 0.9;
uniform float u_occlusion_bias = 0.15;                        // metres in front before the ring shows

void vertex() {
	// Camera-facing billboard (PlaneMesh lies in XZ; map its Y-normal to the view direction), same as vortex_plasma.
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
	// Linear view-space depth of the opaque scene at this pixel (Godot 4.3+ reversed-Z NDC convention).
	float raw = texture(u_depth_tex, SCREEN_UV).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
	float scene_lin = -view.z / view.w;
	float frag_lin = -VERTEX.z;
	float occluded = smoothstep(u_occlusion_bias, u_occlusion_bias + 0.35, frag_lin - scene_lin);

	vec2 c = (UV - vec2(0.5)) * 2.0;
	float r = length(c);
	float ang = atan(c.y, c.x);

	// Crisp outline ring with a slow rotating dash, plus a faint warm core hint and soft outer glow.
	float ring = 1.0 - smoothstep(0.0, u_ring_width, abs(r - u_ring_radius));
	float dash = 0.55 + 0.45 * step(0.0, sin(ang * 6.0 - TIME * 1.6));
	float glow = exp(-pow((r - u_ring_radius) / (u_ring_width * 3.5), 2.0)) * 0.35;
	float core = (1.0 - smoothstep(0.0, u_ring_radius * 0.55, r)) * 0.22;

	vec3 col = u_ring_color.rgb * (ring * dash + glow) + u_core_color.rgb * core;
	float a = clamp(ring * dash + glow + core, 0.0, 1.0) * occluded * u_opacity;
	ALBEDO = col;
	ALPHA = a;
}
