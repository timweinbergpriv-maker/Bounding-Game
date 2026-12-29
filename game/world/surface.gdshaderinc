// One quiet colour per surface, broken up by a little grain. The colour comes from the vertices.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float grain_metres = 1.5;
uniform float grain = 0.25;
uniform float roughness = 0.92;
// How much snow stays on it when the land lies under snow, and how much rain it takes up. 0 for what is under a roof or carried.
uniform float open_to_sky = 0.0;
// Snow lies at least so thick on all of it, for small things close together that carry one cover.
uniform float covered = 0.0;
global uniform float snow;
global uniform float wet;

varying vec3 place;
varying vec3 side;
varying float upward;
varying float above_root;

void vertex() {
	place = VERTEX + vec3(float(INSTANCE_ID % 97) * 0.37);
	side = abs(NORMAL);
	above_root = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y - MODEL_MATRIX[3].y;
	upward = normalize(mat3(MODEL_MATRIX) * NORMAL).y;
}

void paint_surface(vec3 paint, out vec3 albedo) {
	vec3 weight = side / (side.x + side.y + side.z);
	vec3 at = place / grain_metres;
	float n = texture(noise, at.zy).r * weight.x + texture(noise, at.xz).r * weight.y + texture(noise, at.xy).r * weight.z;
	float fine = texture(noise, (at.xz + at.yy) * 5.3).r;
	albedo = pow(paint, vec3(2.2)) * (1.0 + (n - 0.5) * 2.0 * grain + (fine - 0.5) * grain);
	albedo *= 1.0 - 0.3 * wet * open_to_sky;
	albedo = mix(albedo, vec3(0.74, 0.78, 0.84), snow * open_to_sky * max(covered, smoothstep(0.15, 0.55, upward + (n - 0.5) * 0.5)));
}
