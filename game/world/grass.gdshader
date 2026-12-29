shader_type spatial;
render_mode cull_disabled;

// Dry grass: lit like the ground it stands on, moving a little in the wind.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
global uniform sampler2D pits : repeat_disable, filter_linear;
global uniform float snow;
global uniform float wet;
uniform float sway = 0.07;

varying float light_share;

void vertex() {
	vec3 root = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float gust = textureLod(noise, root.xz / 23.0 + TIME * 0.035, 0.0).r - 0.5;
	float flutter = sin(TIME * 2.3 + root.x * 3.1 + root.z * 2.3) * 0.12;
	float height = VERTEX.y;
	vec3 push = (inverse(MODEL_MATRIX) * vec4(gust * 2.0 + flutter, 0.0, gust, 0.0)).xyz;
	VERTEX += push * sway * height * 3.0;
	NORMAL = normalize(mix(NORMAL, vec3(0.0, 1.0, 0.0), 0.8));
	// Where the ground has been dug up there is no grass left.
	if (textureLod(pits, root.xz / vec2(textureSize(pits, 0)), 0.0).r > 0.04) VERTEX = vec3(0.0);
	light_share = COLOR.a;
}

void fragment() {
	if (!FRONT_FACING) NORMAL = -NORMAL;
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz + NORMAL * 0.3);
	ALBEDO = mix(pow(COLOR.rgb, vec3(2.2)) * (1.0 - 0.25 * wet), vec3(0.7, 0.74, 0.8), snow * 0.55);
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
	BACKLIGHT = ALBEDO * 0.35;
}
