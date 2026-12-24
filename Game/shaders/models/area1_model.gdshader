shader_type spatial;
render_mode unshaded, cull_back, fog_disabled, shadows_disabled;
// Area 1, Cellular Matrix: wet microscope light with a thin film sheen
const vec3 KEY_DIR = vec3(-0.42, 0.78, 0.46);
const vec3 KEY_COLOR = vec3(0.86, 0.96, 0.92);
const vec3 SKY_COLOR = vec3(0.17, 0.24, 0.33);
const vec3 GROUND_COLOR = vec3(0.16, 0.10, 0.26);
const vec3 RIM_COLOR = vec3(0.42, 0.95, 0.95);
const vec3 CORE_COLOR = vec3(1.0, 0.86, 0.42);
#define FILM_SHEEN 0.40
#include "res://shaders/models/model_common.gdshaderinc"
