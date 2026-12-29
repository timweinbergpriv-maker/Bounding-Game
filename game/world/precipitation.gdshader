shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;

// Rain or snow in a box in front of the camera. Every drop falls through the box over and over and keeps its place in the
// world while the camera moves, so there is nothing to work out outside of this shader.
global uniform float brightness;
uniform vec3 middle;
uniform float box = 40.0;
uniform vec3 fall = vec3(1.5, -9.0, 0.6);
uniform vec2 size = vec2(0.012, 0.5);
// Snowflakes drift from side to side.
uniform float drift = 0.0;
uniform vec3 color : source_color = vec3(0.8, 0.85, 0.9);
uniform float strength = 0.3;

varying float fade;

float hash(float n) {
	return fract(sin(n * 12.9898) * 43758.5453);
}

void vertex() {
	float id = float(INSTANCE_ID);
	vec3 start = vec3(hash(id), hash(id + 0.31), hash(id + 0.73));
	float pace = 0.8 + 0.4 * hash(id + 0.17);
	vec3 at = start * box + fall * pace * TIME;
	at += drift * vec3(sin(TIME * 0.9 + id), 0.0, cos(TIME * 0.7 + id * 1.7));
	at = mod(at - middle + box * 0.5, box) - box * 0.5;
	vec3 inside = abs(at) / (box * 0.5);
	at += middle;
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 along = normalize(fall);
	vec3 to_eye = normalize(eye - at);
	vec3 across = normalize(cross(along, to_eye));
	vec3 up = drift > 0.0 ? cross(to_eye, across) : along;
	VERTEX = at + across * VERTEX.x * size.x + up * VERTEX.y * size.y;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(VERTEX, 1.0);
	fade = (1.0 - smoothstep(0.75, 1.0, max(inside.x, max(inside.y, inside.z)))) * smoothstep(1.0, 4.0, distance(eye, at));
}

void fragment() {
	vec2 from_middle = abs(UV - 0.5) * 2.0;
	float shape = drift > 0.0 ? 1.0 - smoothstep(0.3, 1.0, length(from_middle)) : (1.0 - from_middle.x) * (1.0 - from_middle.y * from_middle.y);
	ALBEDO = color * brightness;
	ALPHA = strength * shape * fade;
}
