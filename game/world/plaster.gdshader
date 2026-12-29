shader_type spatial;

// Old lime plaster that has come off in places, down to the bricks.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform float damage = 0.36;
uniform float seed = 0.0;

varying vec3 place;
varying vec3 side;

void vertex() {
	place = VERTEX;
	side = NORMAL;
}

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5);
}

void fragment() {
	vec2 at = vec2(abs(side.x) > abs(side.z) ? place.z + 13.0 : place.x, place.y);
	float broad = texture(noise, (at + seed) / 9.0).r;
	float rough = texture(noise, (at.yx + seed) / 1.7).r;
	float fine = texture(noise, at / 0.45).r;

	// Damp from below loosens the plaster near the ground first.
	float loose = broad + (rough - 0.5) * 0.35 + (fine - 0.5) * 0.06 - 0.12 * smoothstep(1.2, 0.0, at.y);
	float plaster = smoothstep(damage, damage + 0.012, loose);
	float edge = smoothstep(damage + 0.05, damage + 0.012, loose) * plaster;

	vec2 brick = vec2(at.x / 0.25, at.y / 0.077);
	brick.x += 0.5 * mod(floor(brick.y), 2.0);
	vec2 inside = fract(brick);
	float soft = fwidth(brick.y) * 0.7;
	float mortar = 1.0 - smoothstep(0.03, 0.05 + soft, inside.x) * smoothstep(0.1, 0.16 + soft, inside.y);
	vec3 brick_color = mix(vec3(0.33, 0.135, 0.075), vec3(0.42, 0.21, 0.125), hash(floor(brick)));
	brick_color = mix(brick_color, vec3(0.42, 0.37, 0.30), mortar * 0.8 / (1.0 + soft * 2.5)) * (0.75 + fine * 0.5);

	vec3 plaster_color = pow(COLOR.rgb, vec3(2.2)) * (0.86 + 0.28 * texture(noise, at / 4.0).r) * (0.95 + fine * 0.1);
	// Stains and trowel marks from a photograph, without its colour.
	float stain = dot(mix(texture(photo, at / 2.3).rgb, texture(photo, at.yx / 6.1 + seed).rgb, 0.5), vec3(0.33)) / 0.242;
	plaster_color *= mix(1.0, clamp(stain, 0.3, 1.5), 0.9);
	plaster_color = mix(plaster_color, plaster_color * vec3(1.12, 1.1, 1.05), edge);
	float dirt = smoothstep(0.9, 0.0, at.y + (rough - 0.5) * 0.9);
	plaster_color = mix(plaster_color, vec3(0.30, 0.235, 0.155), dirt * 0.6);
	// The step between plaster and brick lies in shadow.
	float shade = 1.0 - 0.45 * smoothstep(damage - 0.03, damage, loose) * (1.0 - plaster);

	ALBEDO = mix(brick_color, plaster_color, plaster) * shade;
	ROUGHNESS = 0.95;
	SPECULAR = 0.2;
}
