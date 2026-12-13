shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;

uniform float wind_strength = 0.45;
uniform float wind_angle = 0.4;
uniform float fade_dist = 82.0;

varying float blade_fade;

void vertex() {
	vec3 wp = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float h_factor = clamp(1.0 - UV.y, 0.0, 1.0);
	float sway = sin(TIME * 2.4 + wp.x * 0.37 + wp.z * 0.29) * 0.14 * wind_strength;
	float gust = cos(TIME * 4.1 + wp.x * 0.8 + wp.z * 0.6) * 0.05 * wind_strength;
	vec2 wdir = vec2(cos(wind_angle), sin(wind_angle));
	VERTEX.x += (sway + gust) * h_factor * h_factor * wdir.x;
	VERTEX.z += (sway + gust) * h_factor * h_factor * wdir.y;

	vec3 cam_pos = INV_VIEW_MATRIX[3].xyz;
	float d = distance(wp.xz, cam_pos.xz);
	blade_fade = 1.0 - smoothstep(fade_dist * 0.7, fade_dist, d);
}

void fragment() {
	if (blade_fade < 0.05) {
		discard;
	}
	vec3 col = COLOR.rgb;
	float tip = clamp(1.0 - UV.y, 0.0, 1.0);
	ALBEDO = col * mix(0.65, 1.18, tip);
	ROUGHNESS = 0.85;
	METALLIC = 0.0;
	BACKLIGHT = col * 0.25;
}
