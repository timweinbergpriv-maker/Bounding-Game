shader_type spatial;

// The ground. The vertices say how much earth (red), track (green) and damp (blue) there is.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform vec3 grass : source_color = vec3(0.53, 0.55, 0.345);
uniform vec3 dry_grass : source_color = vec3(0.65, 0.61, 0.41);
uniform vec3 earth : source_color = vec3(0.675, 0.575, 0.435);
uniform vec3 track : source_color = vec3(0.60, 0.495, 0.365);

varying vec3 place;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float height_at(vec2 p) {
	return texture(noise, p / 5.3).r * 0.11 + texture(noise, p.yx / 1.3).r * 0.018;
}

void fragment() {
	vec2 p = place.xz;
	float broad = texture(noise, p / 31.0).r;
	float middle = texture(noise, p.yx / 7.0).r;
	float fine = texture(noise, p / 0.9).r;
	float grit = texture(noise, p.yx / 0.23).r;

	// The border between grass and earth frays out.
	float fray = (middle - 0.5) * 0.7 + (fine - 0.5) * 0.45 + (grit - 0.5) * 0.15;
	float bare = smoothstep(0.42, 0.6, COLOR.r + fray);
	float driven = smoothstep(0.3, 0.75, COLOR.g + fray * 0.5);

	vec3 green = mix(grass, dry_grass, smoothstep(0.35, 0.65, broad + (middle - 0.5) * 0.4));
	green *= 0.9 + 0.2 * fine;
	vec3 brown = mix(earth, track, driven) * (0.72 + 0.45 * middle + 0.12 * grit);
	vec3 color = mix(green, brown, bare);
	color *= 1.0 - 0.38 * COLOR.b;
	// A few small pebbles.
	float pebble = smoothstep(0.79, 0.81, texture(noise, p / 0.61 + 0.37).r) * bare;
	color = mix(color, vec3(0.50, 0.44, 0.35), pebble * 0.45);

	float step_size = 0.03;
	float here = height_at(p);
	vec2 slope = vec2(height_at(p + vec2(step_size, 0.0)) - here, height_at(p + vec2(0.0, step_size)) - here) / step_size;
	float strength = mix(0.3, 0.75, bare) * clamp(1.6 - length(VERTEX) / 70.0, 0.15, 1.0);
	vec3 bumped = normalize(vec3(-slope.x * strength, 1.0, -slope.y * strength));
	vec3 flat_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(flat_normal + bumped - vec3(0.0, 1.0, 0.0)), 0.0)).xyz);

	ALBEDO = color;
	ROUGHNESS = mix(1.0, 0.72, COLOR.b);
	SPECULAR = 0.2;
}
