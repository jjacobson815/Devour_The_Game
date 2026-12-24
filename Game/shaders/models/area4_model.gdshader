shader_type spatial;
render_mode unshaded, cull_back, fog_disabled, shadows_disabled;
// Area 4, Star System: starlight on black iron, magma light from below
const vec3 KEY_DIR = vec3(0.55, 0.62, 0.56);
const vec3 KEY_COLOR = vec3(1.60, 1.10, 0.72);
const vec3 SKY_COLOR = vec3(0.17, 0.12, 0.16);
const vec3 GROUND_COLOR = vec3(0.48, 0.16, 0.04);
const vec3 RIM_COLOR = vec3(1.00, 0.46, 0.14);
const vec3 CORE_COLOR = vec3(1.0, 0.95, 0.80);

#include "res://shaders/models/model_common.gdshaderinc"
