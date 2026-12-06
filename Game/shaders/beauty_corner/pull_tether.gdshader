shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 u_p0 = vec3(0.0, 0.0, 0.0);
uniform vec3 u_p1 = vec3(1.5, 1.0, 0.0);
uniform vec3 u_p2 = vec3(3.8, 0.3, -1.2);
uniform float u_width : hint_range(0.02, 1.5) = 0.24;
uniform vec3 u_color_outer : source_color = vec3(1.0, 0.58, 0.16);
uniform float u_intensity : hint_range(0.0, 4.0) = 1.45;

void vertex() {
	float t = clamp(UV.x, 0.0, 1.0);
	float omt = 1.0 - t;

	vec3 pos = omt * omt * u_p0 + 2.0 * omt * t * u_p1 + t * t * u_p2;
	vec3 d_pos = 2.0 * omt * (u_p1 - u_p0) + 2.0 * t * (u_p2 - u_p1);
	float tan_len = length(d_pos);
	vec3 tangent = tan_len > 1e-4 ? (d_pos / tan_len) : vec3(1.0, 0.0, 0.0);

	vec3 cam_pos = INV_VIEW_MATRIX[3].xyz;
	vec3 to_cam = cam_pos - pos;
	float cam_len = length(to_cam);
	vec3 view_dir = cam_len > 1e-4 ? (to_cam / cam_len) : vec3(0.0, 0.0, 1.0);

	vec3 side_raw = cross(tangent, view_dir);
	float side_len = length(side_raw);
	vec3 normal = side_len > 1e-4 ? (side_raw / side_len) : vec3(0.0, 1.0, 0.0);

	float end_taper = smoothstep(0.0, 0.10, t) * smoothstep(1.0, 0.86, t);
	float mid_swell = 0.35 + 0.65 * sin(t * 3.14159265);
	float half_w = u_width * 0.5 * (0.28 + 0.72 * end_taper) * mid_swell;

	float side_sign = UV.y * 2.0 - 1.0;
	vec3 world_pos = pos + normal * (side_sign * half_w);

	MODELVIEW_MATRIX = VIEW_MATRIX;
	VERTEX = world_pos;
}

void fragment() {
	float core = exp(-pow((UV.y - 0.5) * 7.0, 2.0));
	float sheath = exp(-pow((UV.y - 0.5) * 2.6, 2.0));

	float pulse_a = 0.55 + 0.45 * sin(TIME * 3.8 - UV.x * 14.0);
	float pulse_b = pow(0.5 + 0.5 * sin(TIME * 6.4 - UV.x * 24.0 + 1.2), 3.0);
	// Fade before reaching the pitch-black event horizon core so black hole center stays pure black
	float end_fade = smoothstep(0.0, 0.05, UV.x) * smoothstep(0.88, 0.72, UV.x);

	vec3 core_col = vec3(2.4, 2.15, 1.55) * core * (0.85 + 0.55 * pulse_b);
	vec3 outer_col = u_color_outer * sheath * (0.55 + 0.65 * pulse_a);

	vec3 col = (core_col + outer_col) * (u_intensity * end_fade);
	float alpha = clamp((core * 0.95 + sheath * 0.45) * end_fade * u_intensity, 0.0, 1.0);
	ALBEDO = col;
	ALPHA = alpha;
}
