shader_type spatial;
render_mode cull_disabled;

// Slow, turbid water. The vertex colour is the depth: at the bank one sees the ground through it.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform vec3 shallow : source_color = vec3(0.27, 0.31, 0.27);
uniform vec3 deep : source_color = vec3(0.14, 0.185, 0.17);

varying vec3 place;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float ripples(vec2 p) {
	return texture(noise, p / 6.0 + TIME * vec2(0.006, 0.011)).r + 0.45 * texture(noise, p.yx / 2.1 - TIME * vec2(0.017, 0.009)).r;
}

void fragment() {
	float depth = COLOR.r;
	vec2 p = place.xz;
	const float step_size = 0.25;
	float here = ripples(p);
	vec2 slope = vec2(ripples(p + vec2(step_size, 0.0)) - here, ripples(p + vec2(0.0, step_size)) - here) / step_size;
	// Gentle, and calmer still from afar, where single ripples would only glitter.
	slope *= 0.05 * clamp(1.3 - length(VERTEX) / 80.0, 0.15, 1.0);
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(vec3(-slope.x, 1.0, -slope.y)), 0.0)).xyz);
	ALBEDO = mix(shallow, deep, smoothstep(0.1, 0.8, depth));
	ALPHA = smoothstep(0.0, 0.12, depth) * mix(0.6, 0.95, smoothstep(0.05, 0.5, depth));
	// Rough enough that the low sun lies on it as a sheen and not as white sparks.
	ROUGHNESS = 0.42;
	SPECULAR = 0.35;
}
