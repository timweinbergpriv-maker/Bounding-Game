shader_type spatial;

// The soldier model. Cloth and gear take the colour of the side; skin and leather keep theirs.
uniform sampler2D base : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D bumps : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
// Washed out or new: no two uniforms are quite alike.
instance uniform float wear : hint_range(-1.0, 1.0) = 0.0;
uniform vec3 cloth : source_color = vec3(0.33, 0.35, 0.235);

void fragment() {
	vec3 own = texture(base, UV).rgb;
	float light = dot(own, vec3(0.3, 0.6, 0.1));
	float warmth = smoothstep(1.35, 1.75, own.r / max(own.g, 0.004));
	// The cloth of the picture has a brightness of about 0.055.
	vec3 dyed = cloth * 1.35 * (1.0 + 0.16 * wear) * mix(vec3(1.0), vec3(1.05, 1.0, 0.9), 0.5 + 0.5 * wear) * mix(1.0, clamp(light / 0.055, 0.0, 2.2), 1.0);
	vec3 bare = own * vec3(0.8, 0.86, 0.74) * mix(vec3(1.7, 1.75, 1.5), vec3(1.0), smoothstep(0.05, 0.2, light));
	ALBEDO = mix(dyed, bare, warmth);
	NORMAL_MAP = texture(bumps, UV).rgb;
	NORMAL_MAP_DEPTH = 1.3;
	ROUGHNESS = 0.88;
	SPECULAR = 0.25;
}