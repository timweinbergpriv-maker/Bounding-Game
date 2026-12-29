shader_type spatial;
#include "surface.gdshaderinc"

// Branches right in front of the camera dissolve, so that they do not hide the soldiers.
uniform float gone_until = 9.0;
uniform float whole_from = 17.0;

void fragment() {
	if (!IN_SHADOW_PASS) {
		float raster = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		if (smoothstep(gone_until, whole_from, length(VERTEX)) <= raster) discard;
	}
	paint_surface(COLOR.rgb, ALBEDO);
	ROUGHNESS = roughness;
	SPECULAR = 0.25;
}
