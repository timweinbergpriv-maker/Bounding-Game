shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;

// One puff of a smoke cloud: a ragged spot that faces the camera and fades out where it meets the ground.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform sampler2D depth : hint_depth_texture, filter_nearest;
// Smoke has no light of its own: at night it is as dark as the land.
global uniform float brightness;
// Where the sun stands, and how much brighter smoke is on that side.
global uniform vec3 sunward;
global uniform float sunlit;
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
	// A puff is round: the side to the sun is light and warm, the other one lies in its own shade.
	vec2 aside = (UV - 0.5) * 2.0;
	float detail = texture(noise, UV * 1.3 + vec2(number * 0.21, number * 0.47 + TIME * 0.01)).r - 0.5;
	vec3 out_view = normalize(vec3(aside.x, -aside.y, sqrt(max(0.05, 1.0 - dot(aside, aside)))) + vec3(detail, detail, 0.0) * 1.4);
	float lit = clamp(dot((INV_VIEW_MATRIX * vec4(out_view, 0.0)).xyz, sunward) * 0.6 + 0.5, 0.0, 1.0);
	vec3 light = mix(vec3(1.0), mix(vec3(0.42, 0.46, 0.52), vec3(1.28, 1.2, 1.08), lit), sunlit);
	// More red than there can be says how hot it is. The colour of the puff then follows from the other two.
	float hot = clamp((COLOR.r - 1.0) / 3.0, 0.0, 1.0);
	vec3 paint = hot > 0.0 ? vec3(min(1.0, COLOR.g * 1.25), COLOR.gb) : COLOR.rgb;
	// Fire breaks out between the soot, brightest inside, and goes out from the edge.
	float tongues = texture(noise, UV * 0.8 + vec2(number * 0.13, number * 0.29 - TIME * 0.15)).r;
	float burning = hot * smoothstep(0.75 - 0.6 * hot, 1.05 - 0.4 * hot, tongues + 0.35 * (1.0 - away));
	vec3 fire = mix(vec3(1.5, 0.38, 0.06), vec3(4.2, 2.3, 0.8), burning) * burning;
	vec3 body_color = mix(pow(paint, vec3(2.2)), vec3(0.05, 0.04, 0.034), 0.8 * smoothstep(0.0, 0.25, hot));
	ALBEDO = body_color * mix(0.82, 1.1, n) * light * brightness + fire;
	ALPHA = body * clamp(room / fade_metres, 0.0, 1.0);
}
