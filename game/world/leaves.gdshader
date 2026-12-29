shader_type spatial;
render_mode cull_disabled;

// Twigs full of leaves on flat cards. They let the light through, stir in the wind and give way where they would hide soldiers.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform sampler2D twig : repeat_disable, filter_linear_mipmap;
#include "clearings.gdshaderinc"

global uniform float wet;
global uniform float snow;
uniform float gone_until = 9.0;
uniform float whole_from = 17.0;
uniform float sway = 0.05;

varying float open_share;
varying float shade;
varying vec3 up_at;

void vertex() {
	vec3 root = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec3 at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float gust = textureLod(noise, at.xz / 19.0 + TIME * 0.04, 0.0).r - 0.5;
	float flutter = sin(TIME * 2.7 + at.x * 2.1 + at.z * 1.7 + at.y * 3.0) * 0.25;
	VERTEX += vec3(gust + flutter * 0.4, flutter * 0.3, gust * 0.6) * sway * clamp(VERTEX.y, 0.0, 6.0);
	open_share = hides_men(at, at.y - root.y, INV_VIEW_MATRIX, PROJECTION_MATRIX);
	up_at = vec3(at.xz, normalize(mat3(MODEL_MATRIX) * NORMAL).y);
	// Every tree has a green of its own.
	shade = textureLod(noise, root.xz / 37.0, 0.0).r;
}

void fragment() {
	if (texture(twig, UV).a < 0.45) discard;
	float raster = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
	float near = IN_SHADOW_PASS ? 1.0 : smoothstep(gone_until, whole_from, length(VERTEX));
	if (min(near, 1.0 - (IN_SHADOW_PASS ? 0.75 : 0.92) * open_share) <= raster) discard;
	vec3 leaf = pow(COLOR.rgb, vec3(2.2)) * mix(vec3(0.85, 1.05, 0.8), vec3(1.25, 1.08, 0.85), smoothstep(0.35, 0.65, shade));
	ALBEDO = leaf * (0.65 + 0.6 * texture(twig, UV).r) * (1.0 - 0.25 * wet);
	// Snow lies in clumps on what reaches out flat.
	if (snow > 0.0) ALBEDO = mix(ALBEDO, vec3(0.72, 0.76, 0.82), snow * smoothstep(0.35, 0.6, texture(noise, up_at.xy / 1.9).r + (up_at.z - 0.55) * 0.5 + (0.5 - UV.y) * 0.35));
	ROUGHNESS = mix(0.85, 0.5, wet);
	SPECULAR = 0.2;
	BACKLIGHT = leaf * 0.9 * (1.0 - 0.6 * snow);
}
