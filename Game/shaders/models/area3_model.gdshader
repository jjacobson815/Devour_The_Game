shader_type spatial;
render_mode unshaded, cull_back, fog_disabled, shadows_disabled;
// Area 3, Orbital Grid: hard sunlight, city glow from the planet below
const vec3 KEY_DIR = vec3(-0.62, 0.66, 0.42);
const vec3 KEY_COLOR = vec3(1.55, 1.46, 1.30);
const vec3 SKY_COLOR = vec3(0.12, 0.17, 0.28);
const vec3 GROUND_COLOR = vec3(0.26, 0.17, 0.07);
const vec3 RIM_COLOR = vec3(0.36, 0.62, 1.00);
const vec3 CORE_COLOR = vec3(0.70, 0.92, 1.0);

#include "res://shaders/models/model_common.gdshaderinc"
