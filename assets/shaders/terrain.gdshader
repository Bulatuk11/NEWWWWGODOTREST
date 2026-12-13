shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D rough_tex : hint_default_white, filter_linear_mipmap, repeat_enable;
uniform float tex_scale = 0.14;
uniform float detail_blend = 0.42;

varying vec3 world_pos;
varying vec3 world_nrm;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec2 uv_top = world_pos.xz * tex_scale;
	vec3 alb = texture(albedo_tex, uv_top).rgb;
	vec3 nrm = texture(normal_tex, uv_top).rgb;
	float rgh = texture(rough_tex, uv_top).r;

	// Triplanar side blend on steep rock cliffs
	float steep = 1.0 - clamp(abs(world_nrm.y), 0.0, 1.0);
	if (steep > 0.25) {
		vec2 uv_side = (abs(world_nrm.x) > abs(world_nrm.z)) ? world_pos.zy * tex_scale : world_pos.xy * tex_scale;
		alb = mix(alb, texture(albedo_tex, uv_side).rgb, smoothstep(0.25, 0.75, steep));
		nrm = mix(nrm, texture(normal_tex, uv_side).rgb, smoothstep(0.25, 0.75, steep));
	}

	vec3 vcol = COLOR.rgb;
	ALBEDO = mix(vcol, vcol * (alb * 1.45), detail_blend);
	NORMAL_MAP = nrm;
	NORMAL_MAP_DEPTH = 0.75;
	ROUGHNESS = clamp(mix(0.86, rgh, 0.5) + steep * 0.08, 0.35, 0.98);
	METALLIC = 0.0;
}
