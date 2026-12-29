shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;

// One puff of a smoke cloud: a ragged spot that faces the camera and fades out where it meets the ground.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform sampler2D depth : hint_depth_texture, filter_nearest;
// Smoke has no light of its own: at night it is as dark as the land.
global uniform float brightness;
uniform float fade_metres = 1.6;

varying flat float number;

void vertex() {
	float size = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
	number = float(INSTANCE_ID % 61);
}

void fragment() {
	float n = texture(noise, UV * 0.45 + vec2(number * 0.37, number * 0.61 + TIME * 0.006)).r;
	float away = length(UV - 0.5) * 2.0 + (n - 0.5) * 1.1;
	float body = COLOR.a * (1.0 - smoothstep(0.25, 0.95, away)) * (1.0 - smoothstep(0.85, 1.0, length(UV - 0.5) * 2.0));
	// Many puffs lie over each other, and most of each square is empty.
	if (body < 0.004) discard;
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth, SCREEN_UV).r, 1.0);
	float room = VERTEX.z - behind.z / behind.w;
	ALBEDO = pow(COLOR.rgb, vec3(2.2)) * mix(0.82, 1.1, n) * brightness;
	ALPHA = body * clamp(room / fade_metres, 0.0, 1.0);
}
