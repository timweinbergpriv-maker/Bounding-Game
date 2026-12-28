shader_type spatial;
#include "surface.gdshaderinc"

void fragment() {
	paint_surface(COLOR.rgb, ALBEDO);
	ROUGHNESS = roughness;
	SPECULAR = 0.25;
}
