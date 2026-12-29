// White where men are that the player sees. Whatever stands between them and the camera or the sun gives way.
global uniform sampler2D men : repeat_disable, filter_linear;

// How much a point so far above the ground hides somebody, from 0 to 1, seen from the camera of this pass.
float hides_men(vec3 at, float above, mat4 inverse_view, mat4 projection) {
	vec3 way = projection[3][3] > 0.5 ? -inverse_view[2].xyz : at - inverse_view[3].xyz;
	// Follow the line of sight down to the ground.
	vec2 ground = at.xz + way.xz * (above / max(-way.y, length(way) * 0.2));
	return textureLod(men, ground / (vec2(textureSize(men, 0)) * 2.0), 0.0).r;
}
