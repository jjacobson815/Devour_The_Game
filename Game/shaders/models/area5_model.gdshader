shader_type spatial;
render_mode unshaded, cull_back, fog_disabled, shadows_disabled;
// Area 5, Galactic Endgame: violet nebula light with gold edges
const vec3 KEY_DIR = vec3(-0.36, 0.80, 0.48);
const vec3 KEY_COLOR = vec3(1.06, 0.90, 1.32);
const vec3 SKY_COLOR = vec3(0.26, 0.16, 0.44);
const vec3 GROUND_COLOR = vec3(0.14, 0.06, 0.24);
const vec3 RIM_COLOR = vec3(1.00, 0.74, 0.36);
const vec3 CORE_COLOR = vec3(1.0, 0.88, 0.62);
#define FILM_SHEEN 0.12
#include "res://shaders/models/model_common.gdshaderinc"
