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
uniform vec3 grass_mean = vec3(0.318, 0.234, 0.100);
uniform vec3 earth_mean = vec3(0.088, 0.068, 0.042);
// Cobbles lie where the paving is red, ice where it is green. Rock shows where the land is steep.
uniform bool has_paving = false;
uniform sampler2D paving : repeat_disable, filter_linear;
uniform sampler2D cobbles_photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D cobbles_bumps : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform bool has_rock = false;
uniform sampler2D rock_photo : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_bumps : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
// How strongly the wind has drawn ripples into the sand.
uniform float dunes = 0.0;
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
	green *= mix(vec3(1.0), clamp(photo(grass_photo, p, 2.6) / grass_mean, 0.0, 2.2), 0.85);
	vec3 brown = mix(earth, track, driven) * (0.78 + 0.45 * middle);
	brown *= mix(vec3(1.0), clamp(photo(earth_photo, p, 2.4) / earth_mean, 0.0, 2.4), 0.8);
	vec3 color = mix(green, brown, bare);
	// Fields lie in rows.
	float row = smoothstep(0.25, 0.75, abs(fract(p.y / 1.5 + (middle - 0.5) * 0.12) * 2.0 - 1.0));
	vec3 ploughed = stubble * mix(0.8, 1.04, row) * (0.88 + 0.24 * fine);
	color = mix(color, ploughed, smoothstep(0.4, 0.6, kind.a + fray * 0.6));
	color *= 1.0 - 0.34 * clamp(rut, 0.0, 1.0);
	// Gradients are taken here, because the layers below are only looked up where they are seen.
	vec2 px = dFdx(p);
	vec2 py = dFdy(p);
	vec3 flat_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	float rocky = has_rock ? smoothstep(0.92, 0.82, flat_normal.y + (middle - 0.5) * 0.14) : 0.0;
	vec2 rock_tilt = vec2(0.0);
	if (rocky > 0.01) {
		// A second, larger picture turned against the first one hides that both repeat.
		mat2 turn = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) / 17.0;
		vec3 stone = mix(textureGrad(rock_photo, p / 5.0, px / 5.0, py / 5.0).rgb, textureGrad(rock_photo, turn * p, turn * px, turn * py).rgb, 0.35 + 0.4 * smoothstep(0.4, 0.6, middle));
		rock_tilt = textureGrad(rock_bumps, p / 5.0, px / 5.0, py / 5.0).xy * 2.0 - 1.0;
		color = mix(color, stone * mix(vec3(1.0), vec3(1.25, 1.02, 0.78), dunes) * (0.7 + 0.5 * broad), rocky);
	}
	vec2 laid = has_paving ? texture(paving, p / map_size).rg : vec2(0.0);
	float paved = smoothstep(0.35, 0.65, laid.r + (middle - 0.5) * 0.35) * step(0.02, laid.r);
	// Drifts of snow lie on the ice, and long cracks run through it.
	float frozen = smoothstep(0.4, 0.6, laid.g + (middle - 0.5) * 0.3) * step(0.02, laid.g);
	float drift = smoothstep(0.5, 0.6, texture(noise, p / vec2(210.0, 130.0)).r + (texture(noise, p / vec2(47.0, 21.0)).r - 0.5) * 0.35 + (middle - 0.5) * 0.12);
	float icy = frozen * (1.0 - drift);
	vec2 stone_tilt = vec2(0.0);
	if (paved > 0.01) {
		vec3 stone = textureGrad(cobbles_photo, p / 2.8, px / 2.8, py / 2.8).rgb;
		stone_tilt = textureGrad(cobbles_bumps, p / 2.8, px / 2.8, py / 2.8).xy * 2.0 - 1.0;
		stone = mix(stone, vec3(dot(stone, vec3(0.33))), 0.45) * (0.75 + 0.6 * broad);
		// Worn and dirty where carts have rolled.
		color = mix(color, stone * (1.0 - 0.2 * clamp(rut, 0.0, 1.0)), paved);
	}
	bare = max(bare, max(paved, rocky));
	rut *= 1.0 - paved;
	// A few small pebbles.
	float pebble = smoothstep(0.79, 0.81, texture(noise, p / 0.61 + 0.37).r) * bare * (1.0 - paved);
	color = mix(color, vec3(0.50, 0.44, 0.35), pebble * 0.45);

	float puddle = wet * clamp(rut * 0.8 + smoothstep(0.62, 0.7, broad * 0.5 + middle * 0.5) * bare, 0.0, 1.0);
	float step_size = 0.03;
	float here = height_at(p);
	vec2 slope = vec2(height_at(p + vec2(step_size, 0.0)) - here, height_at(p + vec2(0.0, step_size)) - here) / step_size;
	float strength = mix(0.5, 0.9, bare) * clamp(1.6 - length(VERTEX) / 70.0, 0.15, 1.0) * (1.0 - 0.85 * puddle);
	vec3 bumped = normalize(vec3(-slope.x * strength, 1.0, -slope.y * strength));
	vec3 blades = texture(grass_bumps, p / 2.6).xyz * 2.0 - 1.0;
	vec3 clods = texture(earth_bumps, p / 2.4).xyz * 2.0 - 1.0;
	vec2 ground_tilt = mix(blades.xy * 0.9, clods.xy * 1.2, bare);
	if (dunes > 0.0) {
		// Long, uneven ripples across the wind, gone from afar.
		float wind = dot(p, vec2(0.93, 0.36)) * 9.0 + broad * 26.0 + middle * 7.0;
		ground_tilt += vec2(0.93, 0.36) * cos(wind) * 0.32 * dunes * (1.0 - bare) * smoothstep(60.0, 15.0, length(VERTEX));
	}
	ground_tilt = mix(mix(ground_tilt, rock_tilt * 1.5, rocky), stone_tilt * 1.3, paved);
	vec2 tilt = ground_tilt * clamp(1.5 - length(VERTEX) / 90.0, 0.25, 1.0) * (1.0 - 0.85 * puddle) * (1.0 - 0.7 * snow);
	bumped = normalize(bumped + vec3(tilt.x, 0.0, -tilt.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(flat_normal + bumped - vec3(0.0, 1.0, 0.0)), 0.0)).xyz);

	// Snow covers the meadows and is worn through on the tracks, down to the mud in the ruts.
	float cover_of_snow = snow * clamp(0.97 - 0.3 * driven - 0.6 * clamp(rut, 0.0, 1.0) - 0.16 * smoothstep(0.5, 0.75, middle) - 0.12 * smoothstep(0.55, 0.7, fine) - 0.75 * rocky - 0.25 * paved, 0.0, 1.0);
	color = mix(color, vec3(0.74, 0.78, 0.84) * (0.92 + 0.12 * broad), cover_of_snow);
	float crack = smoothstep(0.018, 0.0, abs(texture(noise, p / 43.0 + 0.2).r - 0.5)) + 0.6 * smoothstep(0.02, 0.0, abs(texture(noise, p.yx / 17.0).r - 0.47));
	color = mix(color, mix(vec3(0.19, 0.27, 0.31) * (0.75 + 0.5 * broad), vec3(0.55, 0.63, 0.68), clamp(crack, 0.0, 1.0) * 0.6), icy * 0.9);
	NORMAL = normalize(mix(NORMAL, normalize((VIEW_MATRIX * vec4(flat_normal, 0.0)).xyz), icy * 0.9));
	// Rain darkens the earth and stands in the ruts.
	color *= 1.0 - wet * mix(0.22, 0.42, bare);
	ALBEDO = color;
	ROUGHNESS = mix(mix(1.0, 0.8, clamp(rut, 0.0, 1.0)), 0.4, puddle);
	ROUGHNESS = mix(ROUGHNESS, 0.22, icy);
	SPECULAR = mix(0.2, 0.5, max(puddle, icy));
}