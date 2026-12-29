shader_type spatial;
#include "surface.gdshaderinc"

// Painted steel: a little shine where it is clean, dull mud thrown up from below, and streaks that the rain has drawn.
uniform vec3 mud : source_color = vec3(0.36, 0.29, 0.2);
uniform float dirt = 1.0;
// 0 for a turret or a gun, which stand high above the road.
uniform float low_part = 1.0;

void fragment() {
	paint_surface(COLOR.rgb, ALBEDO);
	vec2 at = side.x > side.z ? place.zy : place.xy;
	if (side.y > 0.7) at = place.xz;
	float broad = texture(noise, at / 3.1).r;
	float fine = texture(noise, at / 0.7).r;
	float streak = texture(noise, vec2(at.x / 0.35, at.y / 5.0)).r;
	float low = clamp(1.25 - above_root * 0.9, 0.0, 1.0) * low_part;
	float patches = broad * 0.6 + fine * 0.4;
	float muddy = dirt * (0.85 * smoothstep(0.75, 1.25, patches + 0.7 * low) + 0.22 * smoothstep(0.5, 0.8, patches));
	float run = dirt * 0.22 * smoothstep(0.55, 0.75, streak) * (1.0 - smoothstep(0.5, 0.8, side.y));
	// The paint has flaked off in small spots.
	float chip = dirt * smoothstep(0.765, 0.785, texture(noise, at / 0.31 + 0.3).r) * (1.0 - muddy);
	ALBEDO = mix(ALBEDO * (1.0 - run), vec3(0.09, 0.085, 0.08), chip * 0.5);
	ALBEDO = mix(ALBEDO, mud * (0.7 + 0.6 * fine) * (1.0 - 0.4 * wet), muddy);
	ROUGHNESS = mix(mix(0.62, 0.35, wet), 0.96, muddy);
	SPECULAR = mix(0.45, 0.1, muddy);
}
