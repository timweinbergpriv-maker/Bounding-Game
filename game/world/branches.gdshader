shader_type spatial;
#define BOUGHS_GIVE_WAY
#include "clearings.gdshaderinc"

varying float open_share;
varying flat float order;

#include "surface.gdshaderinc"

// Branches right in front of the camera dissolve, and one bough after the other gives way above soldiers.
uniform float gone_until = 9.0;
uniform float whole_from = 17.0;

void fragment() {
	if (!IN_SHADOW_PASS) {
		if (open_share > order) discard;
		float near = smoothstep(gone_until, whole_from, length(VERTEX));
		if (near < 1.0 && near <= fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))))) discard;
	}
	paint_surface(COLOR.rgb, ALBEDO);
	ROUGHNESS = roughness;
	SPECULAR = 0.25;
}
