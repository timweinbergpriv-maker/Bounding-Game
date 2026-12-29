shader_type spatial;
#include "surface.gdshaderinc"
#include "clearings.gdshaderinc"

// Branches right in front of the camera dissolve, so that they do not hide the soldiers.
uniform float gone_until = 9.0;
uniform float whole_from = 17.0;

void fragment() {
	if (!IN_SHADOW_PASS) {
		float raster = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		float open = hides_men((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, above_root, INV_VIEW_MATRIX, PROJECTION_MATRIX) * smoothstep(1.0, 2.5, above_root);
		if (min(smoothstep(gone_until, whole_from, length(VERTEX)), 1.0 - 0.8 * open) <= raster) discard;
	}
	paint_surface(COLOR.rgb, ALBEDO);
	ROUGHNESS = roughness;
	SPECULAR = 0.25;
}
