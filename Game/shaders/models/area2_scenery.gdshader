shader_type spatial;
render_mode unshaded, cull_back, fog_disabled, shadows_disabled;
// Area 2 scenery and walls. Same look as area2_model, but it dissolves where it would hide the player.
// Area 2, Abyssal Biosphere: cold light from above, warm vent light from below
const vec3 KEY_DIR = vec3(-0.30, 0.90, 0.32);
const vec3 KEY_COLOR = vec3(0.72, 1.06, 1.20);
const vec3 SKY_COLOR = vec3(0.16, 0.34, 0.48);
const vec3 GROUND_COLOR = vec3(0.22, 0.10, 0.06);
const vec3 RIM_COLOR = vec3(0.20, 0.82, 0.98);
const vec3 CORE_COLOR = vec3(0.80, 1.0, 1.0);
#define FILM_SHEEN 0.18
#define SEE_THROUGH
#include "res://shaders/models/model_common.gdshaderinc"
