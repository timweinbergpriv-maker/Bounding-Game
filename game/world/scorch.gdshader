shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;

// Soot and holes burnt into canvas and paint, laid over what a building is made of.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float damage = 0.5;

varying vec3 place;
varying vec3 side;

void vertex() {
	place = VERTEX;
	side = NORMAL;
}

void fragment() {
	vec2 at = abs(side.y) > 0.5 ? place.xz : abs(side.x) > abs(side.z) ? place.zy : place.xy;
	float burnt = texture(noise, at / 9.0).r + (texture(noise, at.yx / 2.1).r - 0.5) * 0.45;
	float edge = mix(0.85, 0.35, damage);
	float hole = smoothstep(edge, edge + 0.02, burnt);
	float soot = smoothstep(edge - 0.28, edge, burnt);
	ALBEDO = mix(vec3(0.035, 0.03, 0.026), vec3(0.004), hole);
	ALPHA = max(soot * 0.75, hole * 0.97);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
