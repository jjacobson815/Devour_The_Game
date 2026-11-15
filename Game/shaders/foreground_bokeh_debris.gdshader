shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, fog_disabled;

uniform vec4 debris_tint : source_color = vec4(0.28, 0.88, 0.82, 0.22);
uniform float focal_distance = 12.0;
uniform float layer_alpha : hint_range(0.0, 1.0) = 0.45;
uniform vec2 cam_velocity = vec2(0.0);
uniform float turbulence_strength : hint_range(0.0, 2.0) = 0.0;

varying float v_kind;
varying float v_near;

void vertex() {
	float seed = INSTANCE_CUSTOM.x;
	v_kind = INSTANCE_CUSTOM.y;
	v_near = clamp(1.0 - INSTANCE_CUSTOM.z, 0.0, 1.0);
	float parallax_w = max(INSTANCE_CUSTOM.w, 0.25);

	// Gentle organic drift + subtle camera-velocity parallax in the camera XY plane
	float t = TIME * (0.42 + seed * 0.38);
	vec2 drift = vec2(sin(t + seed * 6.28318), cos(t * 0.81 + seed * 12.56637)) * (0.08 + turbulence_strength * 0.14);
	vec2 parallax = -cam_velocity * 0.003 * parallax_w;

	vec3 view_pos = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0)).xyz;
	view_pos.xy += drift + parallax;

	// Billboard quad toward camera while preserving instance scale
	float sx = length(MODEL_MATRIX[0].xyz);
	float sy = length(MODEL_MATRIX[1].xyz);

	MODELVIEW_MATRIX = mat4(
		vec4(sx, 0.0, 0.0, 0.0),
		vec4(0.0, sy, 0.0, 0.0),
		vec4(0.0, 0.0, 1.0, 0.0),
		vec4(view_pos, 1.0)
	);
}

void fragment() {
	vec2 uv = UV * 2.0 - 1.0;
	float r = length(uv);
	if (r > 1.0) {
		discard;
	}

	// Depth-based circle of confusion along camera view Z
	float depth_dist = max(-VERTEX.z, 0.001);
	float coc = clamp(abs(focal_distance - depth_dist) / max(focal_distance, 0.001), 0.12, 1.0);

	if (v_kind < 0.65) {
		// Blurred out-of-focus foreground cellular debris & soft translucent bokeh rings (alpha = 0.16 - 0.28)
		float k_norm = clamp(v_kind / 0.65, 0.0, 1.0);
		float is_ring = smoothstep(0.35, 0.60, k_norm);
		float blur_edge = mix(0.26, 0.54, coc);

		float core_disc = smoothstep(1.0, max(0.05, 1.0 - blur_edge - 0.25), r);
		float bokeh_ring = smoothstep(0.28, 0.68, r) * smoothstep(1.0, 0.72, r);
		float shape = mix(core_disc * 0.70, bokeh_ring * 0.95 + core_disc * 0.22, is_ring);

		float alpha_scale = mix(0.72, 1.27, k_norm);
		float near_fade = mix(1.0, 0.80, v_near);

		ALBEDO = debris_tint.rgb * COLOR.rgb;
		ALPHA = clamp(shape * alpha_scale * debris_tint.a * (0.70 + 0.30 * COLOR.a) * layer_alpha * near_fade, 0.0, 1.0);
	} else {
		// Crisp refractive 3D water micro-bubbles with top-left white specular glint & cyan Fresnel rim
		float near_coc = clamp(coc * (0.45 + 0.65 * v_near), 0.12, 1.0);
		float bubble_r = mix(0.78, 0.94, near_coc);
		float r_b = r / bubble_r;
		if (r_b > 1.0) {
			discard;
		}

		float edge_soft = mix(0.06, 0.30, coc * (0.35 + 0.65 * v_near));
		float outer_mask = smoothstep(1.0, max(0.10, 1.0 - edge_soft), r_b);

		float z_norm = sqrt(max(0.0, 1.0 - min(r_b * r_b, 1.0)));
		float fresnel = pow(1.0 - z_norm, 2.4);
		float rim = smoothstep(0.22, 0.92, fresnel);

		// UV.y = 0 at top -> uv = (-1, -1) is top-left
		vec2 b_uv = uv / bubble_r;
		float glint_dist = length(b_uv - vec2(-0.36, -0.36));
		float glint_radius = mix(0.16, 0.32, coc * v_near);
		float specular_glint = smoothstep(glint_radius, glint_radius * 0.15, glint_dist);

		float bounce_dist = length(b_uv - vec2(0.32, 0.36));
		float caustic_bounce = smoothstep(0.28, 0.04, bounce_dist) * 0.25;

		vec3 cyan_rim_col = mix(vec3(0.22, 0.92, 0.98), debris_tint.rgb * COLOR.rgb, 0.35);
		vec3 bubble_col = cyan_rim_col * (0.14 + rim * 1.15 + caustic_bounce)
		                + vec3(0.96, 0.99, 1.0) * specular_glint * 1.35;

		float bubble_alpha = (0.06 + rim * 0.44 + specular_glint * 0.72 + caustic_bounce * 0.22) * outer_mask;

		ALBEDO = bubble_col;
		ALPHA = clamp(bubble_alpha * (0.65 + 0.35 * COLOR.a) * layer_alpha, 0.0, 1.0);
	}
}
