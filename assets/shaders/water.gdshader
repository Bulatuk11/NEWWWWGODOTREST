shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_disabled, specular_schlick_ggx;

uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D depth_tex : hint_depth_texture, filter_linear_mipmap;
uniform vec3 shallow_color : source_color = vec3(0.08, 0.34, 0.40);
uniform vec3 deep_color : source_color = vec3(0.02, 0.11, 0.17);
uniform vec3 ice_color : source_color = vec3(0.76, 0.88, 0.94);
uniform float wave_speed = 0.045;
uniform float wave_scale = 0.06;
uniform float is_frozen = 0.0;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (is_frozen < 0.5) {
		float w1 = sin(world_pos.x * 0.24 + TIME * 1.45) * 0.06;
		float w2 = cos(world_pos.z * 0.31 - TIME * 1.15) * 0.05;
		VERTEX.y += (w1 + w2);
	}
}

void fragment() {
	vec2 uv1 = world_pos.xz * wave_scale + vec2(TIME * wave_speed, TIME * wave_speed * 0.6);
	vec2 uv2 = world_pos.xz * (wave_scale * 1.7) - vec2(TIME * wave_speed * 0.8, TIME * wave_speed * 0.45);
	vec3 n1 = texture(normal_tex, uv1).rgb;
	vec3 n2 = texture(normal_tex, uv2).rgb;
	vec3 n_mix = normalize(n1 + n2 - 1.0) * 0.5 + 0.5;

	float fresnel = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 3.2);
	vec3 water_col = mix(deep_color, shallow_color, clamp(0.45 + fresnel * 0.55, 0.0, 1.0));
	vec3 final_col = mix(water_col, ice_color, is_frozen);

	// Subtle shoreline foam near Z edges or crests
	float crest = smoothstep(0.06, 0.10, sin(world_pos.x * 0.24 + TIME * 1.45) * 0.06 + cos(world_pos.z * 0.31 - TIME * 1.15) * 0.05);
	final_col = mix(final_col, vec3(0.86, 0.93, 0.96), crest * 0.18 * (1.0 - is_frozen));

	ALBEDO = final_col;
	NORMAL_MAP = n_mix;
	NORMAL_MAP_DEPTH = mix(0.65, 0.22, is_frozen);
	ROUGHNESS = mix(0.08 + fresnel * 0.14, 0.32, is_frozen);
	SPECULAR = mix(0.82, 0.45, is_frozen);
	ALPHA = mix(0.84 + fresnel * 0.14, 0.94, is_frozen);
}
