shader_type spatial;

// One quiet colour per surface, broken up by a little grain. The colour comes from the vertices.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float grain_metres = 1.5;
uniform float grain = 0.25;
uniform float roughness = 0.92;

varying vec3 place;
varying vec3 side;

void vertex() {
	place = VERTEX + vec3(float(INSTANCE_ID % 97) * 0.37);
	side = abs(NORMAL);
}

void fragment() {
	vec3 weight = side / (side.x + side.y + side.z);
	vec3 at = place / grain_metres;
	float n = texture(noise, at.zy).r * weight.x + texture(noise, at.xz).r * weight.y + texture(noise, at.xy).r * weight.z;
	float fine = texture(noise, (at.xz + at.yy) * 5.3).r;
	ALBEDO = pow(COLOR.rgb, vec3(2.2)) * (1.0 + (n - 0.5) * 2.0 * grain + (fine - 0.5) * grain);
	ROUGHNESS = roughness;
	SPECULAR = 0.25;
}
