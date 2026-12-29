shader_type spatial;

// The ground. The cover texture says how much earth (red), track (green), rut (blue) and field (alpha)
// there is; outside of the map its border goes on.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D cover : repeat_disable, filter_linear_mipmap_anisotropic;
// White where holes and trenches have been dug: they are drawn on their own.
global uniform sampler2D pits : repeat_disable, filter_linear;
global uniform float snow;
global uniform float wet;
// Photographs. Only how they differ from their own mean colour counts, so the land keeps its colours.
uniform sampler2D grass_photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D earth_photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D grass_bumps : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D earth_bumps : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
const vec3 GRASS_MEAN = vec3(0.318, 0.234, 0.100);
const vec3 EARTH_MEAN = vec3(0.088, 0.068, 0.042);
uniform vec2 map_size = vec2(200.0);
uniform vec3 grass : source_color = vec3(0.34, 0.375, 0.20);
uniform vec3 dry_grass : source_color = vec3(0.47, 0.44, 0.27);
uniform vec3 earth : source_color = vec3(0.48, 0.41, 0.31);
uniform vec3 track : source_color = vec3(0.40, 0.335, 0.25);
uniform vec3 stubble : source_color = vec3(0.56, 0.46, 0.255);

varying vec3 place;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Two sizes of the same photograph, turned against each other, so that no pattern repeats.
vec3 photo(sampler2D picture, vec2 p, float metres) {
	vec2 turned = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * p;
	return mix(texture(picture, p / metres).rgb, texture(picture, turned / (metres * 3.7)).rgb, 0.4);
}

float height_at(vec2 p) {
	return texture(noise, p / 5.3).r * 0.11 + texture(noise, p.yx / 1.3).r * 0.018;
}

void fragment() {
	vec2 p = place.xz;
	if (textureLod(pits, p / map_size, 0.0).r > 0.12) discard;
	vec4 kind = texture(cover, p / map_size);
	float broad = texture(noise, p / 31.0).r;
	float middle = texture(noise, p.yx / 7.0).r;
	float fine = texture(noise, p / 0.9).r;
	float grit = texture(noise, p.yx / 0.23).r;

	// The border between grass and earth frays out, and here and there the grass is worn.
	float fray = (middle - 0.5) * 0.7 + (fine - 0.5) * 0.45 + (grit - 0.5) * 0.15;
	float worn = 0.34 + 0.6 * (texture(noise, p / 57.0 + 0.4).r - 0.5);
	float bare = smoothstep(0.42, 0.6, max(kind.r, worn * (1.0 - kind.a)) + fray);
	float driven = smoothstep(0.3, 0.75, kind.g + fray * 0.5);
	float rut = kind.b * (0.55 + 0.7 * middle);

	vec3 green = mix(grass, dry_grass, smoothstep(0.35, 0.65, broad + (middle - 0.5) * 0.4));
	green *= 0.8 + 0.4 * fine;
	green *= mix(vec3(1.0), clamp(photo(grass_photo, p, 2.6) / GRASS_MEAN, 0.0, 2.2), 0.85);
	vec3 brown = mix(earth, track, driven) * (0.78 + 0.45 * middle);
	brown *= mix(vec3(1.0), clamp(photo(earth_photo, p, 2.4) / EARTH_MEAN, 0.0, 2.4), 0.8);
	vec3 color = mix(green, brown, bare);
	// Fields lie in rows.
	float row = smoothstep(0.25, 0.75, abs(fract(p.y / 1.5 + (middle - 0.5) * 0.12) * 2.0 - 1.0));
	vec3 ploughed = stubble * mix(0.8, 1.04, row) * (0.88 + 0.24 * fine);
	color = mix(color, ploughed, smoothstep(0.4, 0.6, kind.a + fray * 0.6));
	color *= 1.0 - 0.34 * clamp(rut, 0.0, 1.0);
	// A few small pebbles.
	float pebble = smoothstep(0.79, 0.81, texture(noise, p / 0.61 + 0.37).r) * bare;
	color = mix(color, vec3(0.50, 0.44, 0.35), pebble * 0.45);

	float puddle = wet * clamp(rut * 0.8 + smoothstep(0.62, 0.7, broad * 0.5 + middle * 0.5) * bare, 0.0, 1.0);
	float step_size = 0.03;
	float here = height_at(p);
	vec2 slope = vec2(height_at(p + vec2(step_size, 0.0)) - here, height_at(p + vec2(0.0, step_size)) - here) / step_size;
	float strength = mix(0.5, 0.9, bare) * clamp(1.6 - length(VERTEX) / 70.0, 0.15, 1.0) * (1.0 - 0.85 * puddle);
	vec3 bumped = normalize(vec3(-slope.x * strength, 1.0, -slope.y * strength));
	vec3 blades = texture(grass_bumps, p / 2.6).xyz * 2.0 - 1.0;
	vec3 clods = texture(earth_bumps, p / 2.4).xyz * 2.0 - 1.0;
	vec2 tilt = mix(blades.xy * 0.9, clods.xy * 1.2, bare) * clamp(1.5 - length(VERTEX) / 90.0, 0.25, 1.0) * (1.0 - 0.85 * puddle) * (1.0 - 0.7 * snow);
	bumped = normalize(bumped + vec3(tilt.x, 0.0, -tilt.y));
	vec3 flat_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(flat_normal + bumped - vec3(0.0, 1.0, 0.0)), 0.0)).xyz);

	// Snow covers the meadows and is worn through on the tracks, down to the mud in the ruts.
	float cover_of_snow = snow * clamp(0.97 - 0.3 * driven - 0.6 * clamp(rut, 0.0, 1.0) - 0.16 * smoothstep(0.5, 0.75, middle) - 0.12 * smoothstep(0.55, 0.7, fine), 0.0, 1.0);
	color = mix(color, vec3(0.74, 0.78, 0.84) * (0.92 + 0.12 * broad), cover_of_snow);
	// Rain darkens the earth and stands in the ruts.
	color *= 1.0 - wet * mix(0.22, 0.42, bare);
	ALBEDO = color;
	ROUGHNESS = mix(mix(1.0, 0.8, clamp(rut, 0.0, 1.0)), 0.4, puddle);
	SPECULAR = mix(0.2, 0.5, puddle);
}